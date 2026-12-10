using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace ClashSwitch
{
    /// <summary>
    /// Clash / mihomo 的本地 REST 控制接口（external-controller）。
    ///
    /// ## 为什么要用它
    ///
    /// 「节点体检」这个功能必须能**切换节点**才有意义 —— 只有切过去才知道那条线路的出口 IP 是什么。
    /// 而节点选择状态保存在内核的 cache.db 里，不在 config.yaml 里，改文件完全无效。
    /// 唯一可靠的方式是走 Clash 的 REST API：
    ///
    ///   GET  /proxies                      列出所有代理和当前选中项
    ///   PUT  /proxies/{组名}   {"name":"x"} 在组里选中某个节点
    ///   GET  /group/{组名}/delay?url=…&timeout=…
    ///                                      一次测完组内所有成员的延迟（内核并发测，比自己一个个测快得多）
    ///   GET  /configs                      当前模式（global / rule）
    ///
    /// ## 但这个接口默认是关的
    ///
    /// 实测这台机器的 config.yaml：`external-controller: ""` —— 内核根本没监听控制端口。
    /// 所以要先用 <see cref="EnableEndpoint"/> 写配置，再重启一次 Clash。
    ///
    /// 两个坑：
    ///
    ///   1. Clash Plus 的 MyClashCore 是**以管理员权限**跑的，
    ///      普通权限杀不掉（实测 "Access is denied"），
    ///      所以「开启接口」这一步必须在本程序以管理员身份运行时做。
    ///
    ///   2. 只监听 127.0.0.1 还不够，必须带 secret。
    ///      因为 Clash API 能让任何本地程序改你的代理设置，
    ///      而被篡改的代理设置可以把你的流量导向任意服务器。
    ///
    /// ## 兼容性
    ///
    /// 遵循 Clash 的 API 约定，所以 Clash Verge / mihomo / Clash Meta / Clash for Windows
    /// 都能用 —— 只要它们在 config.yaml 里配了 external-controller。
    /// </summary>
    internal static class ClashApi
    {
        public const int DefaultPort = 9091;

        // =================================================================
        // 端点信息（从 config.yaml 读，不写死）
        // =================================================================

        public class Endpoint
        {
            public string Host = "127.0.0.1";
            public int Port = DefaultPort;
            public string Secret = "";

            public string Base
            {
                get { return "http://" + Host + ":" + Port; }
            }
        }

        /// <summary>
        /// 读控制接口地址和 secret。**只读 config.yaml**。
        ///
        /// ## 为什么不碰 shared_preferences.json（血的教训）
        ///
        /// 2026-12-10 试过把 external-controller / secret 写进
        /// shared_preferences.json 的 `flutter.config.patchClashConfig`，
        /// 想法是「这是 Clash Plus 的源，它生成 config.yaml 时就不会丢」。
        ///
        /// 结果：**Clash Plus 直接起不来了。**
        ///
        ///   Init Failed
        ///   Local data is damaged. A reset is required to fix this issue.
        ///   #0 Migration.migrationIfNeeded (package:cloak/common/migration.dart:32)
        ///   #2 GlobalState.init (package:cloak/state.dart:65)
        ///   #3 main (package:cloak/main.dart:71)
        ///
        /// 那份 JSON 是 Flutter shared_preferences 的存储，Clash Plus 启动时会做
        /// schema 迁移校验，往 patchClashConfig 里塞它不认识的键会被判定为「数据损坏」，
        /// 而这个错误**没有任何自愈路径** —— 用户只能「reset」，等于丢配置。
        ///
        /// 恢复办法：把 `shared_preferences.json.bak-<时间戳>` 覆盖回去
        /// （ClashConfig.Mutate 每次写之前都会自动备份一份）。
        ///
        /// 结论：**只写 config.yaml**。它不是 Clash Plus 校验的数据，
        /// mihomo 内核本就认这个键，坏不了任何东西。
        /// 代价是 Clash Plus 同步配置时可能把它覆盖回 ""，
        /// 所以每次用它之前都重新检查一遍（见 NodeScan 的错误提示）。
        /// </summary>
        public static Endpoint Read()
        {
            // 测试用逃生舱：直接用环境变量指定端点，不读 config.yaml。
            //
            // 存在的理由很实际：这条链路（切节点 → 探测 → 排序）在真实 Clash 上
            // 测一次就要打断用户网络一次，而且要先让用户去开外部控制器。
            // 用假 API 跑一遍可以把解析、流程、排序、兜底全部校验掉。
            //
            //   CLASHSWITCH_CLASH_API=http://127.0.0.1:9999
            //   CLASHSWITCH_CLASH_SECRET=xxx
            var overrideUrl = Environment.GetEnvironmentVariable("CLASHSWITCH_CLASH_API");
            if (!string.IsNullOrEmpty(overrideUrl))
            {
                var oe = new Endpoint();
                oe.Secret = Environment.GetEnvironmentVariable("CLASHSWITCH_CLASH_SECRET") ?? "";
                try
                {
                    var u = new Uri(overrideUrl);
                    oe.Host = u.Host;
                    oe.Port = u.Port;
                }
                catch { return null; }
                return oe;
            }

            var ctl = (ReadYamlScalar("external-controller") ?? "").Trim();
            if (ctl.Length == 0) return null;
            var secret = (ReadYamlScalar("secret") ?? "").Trim();

            var ep = new Endpoint();
            ep.Secret = secret;

            // "127.0.0.1:9090" / ":9090" / "0.0.0.0:9090"
            var idx = ctl.LastIndexOf(':');
            if (idx > 0)
            {
                var host = ctl.Substring(0, idx).Trim();
                int port;
                if (int.TryParse(ctl.Substring(idx + 1).Trim(), out port)) ep.Port = port;
                // 0.0.0.0 / [::] 是对外监听，本地照样连 127.0.0.1
                if (host.Length > 0 && host != "0.0.0.0" && host != "[::]" && host != "::")
                    ep.Host = host.Trim('[', ']');
            }
            else
            {
                int port;
                if (int.TryParse(ctl, out port)) ep.Port = port;
            }
            return ep;
        }

        /// <summary>从 config.yaml 里读一个顶层标量（只为 external-controller / secret 用，不做完整 YAML 解析）</summary>
        static string ReadYamlScalar(string key)
        {
            try
            {
                var path = Path.Combine(Core.ConfigDir ?? "", "config.yaml");
                if (!File.Exists(path)) return null;
                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var t = line.Trim();
                    if (!t.StartsWith(key + ":", StringComparison.Ordinal)) continue;
                    var v = t.Substring(key.Length + 1).Trim();
                    return v.Trim('"', '\'');
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// 开启控制接口。**只写 config.yaml** —— 原因见 <see cref="Read"/> 里那段事故记录。
        /// 已经配好就原样返回，不重复写。
        /// </summary>
        public static bool EnableEndpoint(Action<string> log, out string secret)
        {
            secret = null;
            var ctlValue = "127.0.0.1:" + DefaultPort;

            string ctl, oldSecret;
            ReadYaml(out ctl, out oldSecret);

            if (ctl == ctlValue && !string.IsNullOrEmpty(oldSecret))
            {
                secret = oldSecret;
                return true;
            }

            // 已有 secret 优先复用（换了 secret 会让已经配好的客户端失效）
            var useSecret = !string.IsNullOrEmpty(oldSecret) ? oldSecret : RandomHex(24);
            if (!WriteYamlScalars(ctlValue, useSecret)) return false;

            if (log != null)
            {
                log("已写入 config.yaml：external-controller = " + ctlValue);
                log("secret = " + useSecret);
            }
            secret = useSecret;
            return true;
        }

        /// <summary>从 config.yaml 顶层读</summary>
        static void ReadYaml(out string ctl, out string secret)
        {
            ctl = (ReadYamlScalar("external-controller") ?? "").Trim();
            secret = (ReadYamlScalar("secret") ?? "").Trim();
        }

        /// <summary>
        /// 重启 Clash 让它重新读 config.yaml，然后等控制接口起来。
        ///
        /// 关键实测结论（2026-12-10）：**结束 Clash Plus 的 GUI 进程，内核会跟着退出**，
        /// 再启动 GUI 内核就会回来 —— 而且不需要管理员权限。
        /// （内核本身是提权的，单独杀不掉，但通过 GUI 退出可以。）
        ///
        /// 代价：这期间代理会断约 10 秒。调用前必须让用户知道。
        /// </summary>
        public static bool RestartAndWait(Action<string> log, int waitMs)
        {
            var exe = Core.ClashExe;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return false;

            if (log != null) log("正在重启 Clash（代理会断约 10 秒）…");

            bool killed = false;
            foreach (var name in new[] { "MyClash", "clash-verge", "Clash for Windows", "Clash Verge" })
            {
                foreach (var p in System.Diagnostics.Process.GetProcessesByName(name))
                {
                    try { p.Kill(); killed = true; }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            // 裸 mihomo 内核（非 Clash Plus）只能直接杀
            foreach (var name in new[] { "MyClashCore", "mihomo" })
            {
                foreach (var p in System.Diagnostics.Process.GetProcessesByName(name))
                {
                    try { p.Kill(); killed = true; }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            if (!killed && log != null) log("  [!] 没找到可结束的 Clash 进程，直接尝试启动");

            Thread.Sleep(2500);

            try
            {
                // 用 explorer 代启：从提权进程直接拉起的子进程会随本程序退出而死
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + exe + "\"")
                {
                    UseShellExecute = true
                });
            }
            catch { return false; }

            // 轮询等接口起来（不固定 sleep —— 实测启动时间 3~10 秒不等）
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < waitMs)
            {
                Thread.Sleep(1200);
                var ep = Read();
                if (ep != null && Version(ep, 2500) != null)
                {
                    if (log != null) log("  Clash 已重启，控制接口就绪（" + sw.ElapsedMilliseconds + " ms）");
                    return true;
                }
            }

            if (log != null) log("  [!] 等了 " + (waitMs / 1000) + " 秒控制接口还没起来");
            return false;
        }

        /// <summary>把两行写进 config.yaml。逐行替换，不做 YAML 重排（重排会毁掉用户的手写注释和顺序）。</summary>
        static bool WriteYamlScalars(string controller, string secret)
        {
            try
            {
                var path = Path.Combine(Core.ConfigDir ?? "", "config.yaml");
                if (!File.Exists(path)) return false;

                var lines = new List<string>(File.ReadAllLines(path, Encoding.UTF8));
                bool hasCtl = false, hasSecret = false;

                for (int i = 0; i < lines.Count; i++)
                {
                    var t = lines[i].Trim();
                    if (t.StartsWith("external-controller:", StringComparison.Ordinal))
                    {
                        lines[i] = "external-controller: \"" + controller + "\"";
                        hasCtl = true;
                    }
                    else if (t.StartsWith("secret:", StringComparison.Ordinal))
                    {
                        lines[i] = "secret: \"" + secret + "\"";
                        hasSecret = true;
                    }
                }
                if (!hasCtl) lines.Add("external-controller: \"" + controller + "\"");
                if (!hasSecret) lines.Add("secret: \"" + secret + "\"");

                Util.Backup(path);
                File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
                return true;
            }
            catch { return false; }
        }

        static string RandomHex(int bytes)
        {
            var buf = new byte[bytes];
            using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider())
                rng.GetBytes(buf);
            var sb = new StringBuilder(bytes * 2);
            foreach (var b in buf) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        // =================================================================
        // 基础请求
        // =================================================================

        static string Call(Endpoint ep, string method, string path, string body, int timeoutMs)
        {
            if (ep == null) throw new InvalidOperationException("没有 Clash 控制接口配置");
            var url = ep.Base + path;
            return Core.HttpSend(method, url, body, ep.Secret, timeoutMs);
        }

        /// <summary>接口是否活着（顺带返回版本号）</summary>
        public static string Version(Endpoint ep, int timeoutMs)
        {
            try
            {
                var json = Call(ep, "GET", "/version", null, timeoutMs);
                return Util.JsonField(json, "version") ?? "unknown";
            }
            catch { return null; }
        }

        public static string Mode(Endpoint ep)
        {
            try { return Util.JsonField(Call(ep, "GET", "/configs", null, 4000), "mode"); }
            catch { return null; }
        }

        // =================================================================
        // 代理列表
        // =================================================================

        public class ProxyInfo
        {
            public string Name = "";
            public string Type = "";
            /// <summary>Selector 组当前选中的成员；普通节点为空</summary>
            public string Now = "";
            /// <summary>组内成员</summary>
            public List<string> All = new List<string>();

            public bool IsGroup
            {
                get
                {
                    var t = (Type ?? "").ToLowerInvariant();
                    return t == "selector" || t == "urltest" || t == "fallback" ||
                           t == "loadbalance" || t == "relay";
                }
            }
        }

        /// <summary>取全部代理/组。失败返回 null。</summary>
        public static Dictionary<string, ProxyInfo> Proxies(Endpoint ep, int timeoutMs)
        {
            try
            {
                var json = Call(ep, "GET", "/proxies", null, timeoutMs);
                var root = Util.ParseJson(json);
                if (root == null) return null;

                object raw;
                if (!root.TryGetValue("proxies", out raw)) return null;
                var map = raw as Dictionary<string, object>;
                if (map == null) return null;

                var result = new Dictionary<string, ProxyInfo>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in map)
                {
                    var d = kv.Value as Dictionary<string, object>;
                    if (d == null) continue;

                    var p = new ProxyInfo { Name = kv.Key };
                    object v;
                    if (d.TryGetValue("type", out v) && v != null) p.Type = v.ToString();
                    if (d.TryGetValue("now", out v) && v != null) p.Now = v.ToString();
                    if (d.TryGetValue("all", out v))
                    {
                        // JavaScriptSerializer 对 object 目标可能给 object[] 也可能给
                        // ArrayList —— 直接 as object[] 会静默得到 null，
                        // 结果就是「组里成员数 0」，然后报「找不到可切换的代理组」，
                        // 排查时会一直以为是自己组名找错了（实测踩过）。
                        var arr = v as System.Collections.IEnumerable;
                        if (arr != null && !(v is string))
                            foreach (var x in arr) if (x != null) p.All.Add(x.ToString());
                    }
                    result[p.Name] = p;
                }
                return result;
            }
            catch { return null; }
        }

        /// <summary>在某个组里选中一个节点</summary>
        public static bool Select(Endpoint ep, string group, string node)
        {
            try
            {
                var body = "{\"name\":" + Quote(node) + "}";
                Call(ep, "PUT", "/proxies/" + Uri.EscapeDataString(group), body, 6000);
                return true;
            }
            catch { return false; }
        }

        /// <summary>一次测完组内所有成员的延迟。返回 name → 毫秒（失败的为 -1）。</summary>
        public static Dictionary<string, int> GroupDelay(Endpoint ep, string group, int timeoutMs)
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var path = "/group/" + Uri.EscapeDataString(group) +
                           "/delay?timeout=" + timeoutMs + "&url=" +
                           Uri.EscapeDataString("http://www.gstatic.com/generate_204");
                // 内核是并发测的，但最慢的那个要等满 timeout，所以外层给的预算要放宽
                var json = Call(ep, "GET", path, null, timeoutMs + 6000);
                var root = Util.ParseJson(json);
                if (root == null) return result;

                foreach (var kv in root)
                {
                    int ms = -1;
                    if (kv.Value != null) int.TryParse(kv.Value.ToString(), out ms);
                    result[kv.Key] = ms;
                }
            }
            catch { }
            return result;
        }

        static string Quote(string s)
        {
            if (s == null) return "\"\"";
            return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }
}
