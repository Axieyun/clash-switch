using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ClashSwitch
{
    /// <summary>
    /// 用一份**独立的 mihomo 内核**测单条节点。
    ///
    /// ## 为什么需要它（这是本项目最重要的一次思路转变）
    ///
    /// 一开始想的是「通过 Clash 的 REST 接口切节点」—— 走不通：
    /// Clash Plus 把 config.yaml 和 shared_preferences.json 都自己管着，
    /// 改前者会被覆盖、改后者会让它启动时报 "Local data is damaged"，
    /// 界面上也没有外部控制器开关，内核还提权运行杀不掉。
    ///
    /// 然后想到：**config.yaml 里本来就有每条节点的完整凭据**
    /// （server / port / type / uuid / password / 传输层参数全都齐）。
    /// 那就不需要 Clash 了 —— 自己起一个内核，把那条节点配进去，
    /// 通过它发一个请求，出口 IP 就是答案。
    ///
    /// 好处：
    ///   · 不碰用户正在用的 Clash（一个字节都不改，也不重启）
    ///   · 不需要任何接口/权限
    ///   · 测的是**真实出口 IP**，不是从 server 字段猜的
    ///
    /// ## 为什么不能用 Clash Plus 自己的内核
    ///
    /// `MyClashCore.exe` 是 mihomo 的定制包装版：第一个参数是 unix socket 名
    /// （实测传 -d 会 panic: `dial unix -d`），必须由它的 helper 服务拉起，
    /// 没法当普通内核用。
    ///
    /// 所以下载一份**官方 mihomo** 放到本地缓存里（GPL 开源，运行时从官方 release 取，
    /// 本程序不打包不分发它）。21 MB，一台机器下一次就够。
    ///
    /// ## DNS 的坑（踩过）
    ///
    /// 独立内核启动后第一次请求会失败：
    ///
    ///     dial DIRECT ... error: dns resolve failed: context deadline exceeded
    ///
    /// 原因：这台机器开着 Clash 的 TUN，网卡 DNS 被指到 198.18.0.2（fake-ip 网关），
    /// 任何域名都解析成 198.18.x.x。而独立内核 `dns.enable: false` 时用的是**内部**解析器
    /// （不是系统解析器），没有 nameserver 就直接超时。
    ///
    /// 实测可行的修法：`dns.nameserver: [system]` —— 让它用系统解析器，
    /// 拿到 fake-ip 之后由 TUN 正确还原。已写进生成的配置里，不要再改。
    /// </summary>
    internal static class Mihomo
    {
        const string Version = "v1.19.34";
        const string ZipName = "mihomo-windows-amd64-compatible-" + Version + ".zip";
        const string Url = "https://github.com/MetaCubeX/mihomo/releases/download/" + Version + "/" + ZipName;

        static string CacheDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ClashSwitch", "bin");
            }
        }

        static string ExePath
        {
            get { return Path.Combine(CacheDir, "mihomo.exe"); }
        }

        /// <summary>拿内核路径；没有就下载。返回 null 表示拿不到。</summary>
        public static string EnsureKernel(Action<string> log)
        {
            try
            {
                if (File.Exists(ExePath)) return ExePath;
                Directory.CreateDirectory(CacheDir);

                if (log != null) log("首次使用需要下载一个独立内核（mihomo " + Version + "，约 21 MB）…");

                var zip = Path.Combine(CacheDir, ZipName);
                if (File.Exists(zip)) File.Delete(zip);

                var curl = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe");
                var args = "-sS -L --max-time 300 -o \"" + zip + "\" \"" + Url + "\"";
                Util.Run(curl, args, 320000);

                if (!File.Exists(zip) || new FileInfo(zip).Length < 5 * 1024 * 1024)
                {
                    if (log != null) log("  下载失败（拿不到文件）");
                    return null;
                }

                // 用系统自带的 tar 解 zip —— 省掉对 System.IO.Compression 的引用
                Util.Run("tar", "-xf \"" + zip + "\" -C \"" + CacheDir + "\"", 120000);
                try { File.Delete(zip); } catch { }

                // 压缩包里叫 mihomo-windows-amd64-compatible.exe
                var raw = Path.Combine(CacheDir, "mihomo-windows-amd64-compatible.exe");
                if (File.Exists(raw))
                {
                    if (File.Exists(ExePath)) File.Delete(ExePath);
                    File.Move(raw, ExePath);
                }

                if (!File.Exists(ExePath))
                {
                    if (log != null) log("  解压后没找到 mihomo.exe");
                    return null;
                }
                if (log != null) log("  内核已就绪：" + ExePath);
                return ExePath;
            }
            catch (Exception ex)
            {
                if (log != null) log("  准备内核失败: " + ex.Message);
                return null;
            }
        }

        // =================================================================
        // 跑一条节点
        // =================================================================

        public class ProbeResult
        {
            public bool Ok;
            public string Ip = "";
            public string Country = "";
            public string CountryCode = "";
            public string City = "";
            public string Isp = "";
            public string Error = "";
            public int ElapsedMs;
            /// <summary>重试过（第一次失败）</summary>
            public bool Retried;
        }

        /// <summary>
        /// 用这条节点发一次请求，拿到它的真实出口 IP。
        /// </summary>
        /// <param name="proxyYaml">节点在 config.yaml 里的原始 YAML 片段（几点缩进都行，会重新缩进）</param>
        public static ProbeResult Probe(string kernel, string proxyYaml, int timeoutMs)
        {
            // 最多试两次。两种失败都要重试，但理由不同：
            //
            //   「内核没起来」 —— FindFreePort 拿到端口后立刻释放，
            //                    内核去 bind 时可能已被系统分给别人。换端口就好。
            //
            //   「线路不通」   —— 实测同一条韩国节点，上一轮通、这一轮不通。
            //                    机场线路本来就会抖，多给一次机会能少很多假阴性。
            ProbeResult last = null;
            for (int i = 0; i < 2; i++)
            {
                last = ProbeOnce(kernel, proxyYaml, timeoutMs);
                if (last.Ok) return last;
                Thread.Sleep(600);
            }
            // 两次的耗时加起来才是这条线路的真实代价
            if (last != null) last.Retried = true;
            return last;
        }

        static ProbeResult ProbeOnce(string kernel, string proxyYaml, int timeoutMs)
        {
            var res = new ProbeResult();
            var sw = Stopwatch.StartNew();
            string dir = null;
            Process proc = null;
            var errBuf = new StringBuilder();

            int port = FindFreePort();

            try
            {
                dir = Path.Combine(Path.GetTempPath(), "cs-node-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(dir);

                File.WriteAllText(Path.Combine(dir, "config.yaml"), BuildConfig(proxyYaml, port),
                    new UTF8Encoding(false));

                var psi = new ProcessStartInfo(kernel);
                psi.Arguments = "-d \"" + dir + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WorkingDirectory = dir;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                proc = new Process { StartInfo = psi };
                // 必须把输出读走，否则内核写满管道缓冲会卡住自己。
                // 同时留着最后几行做诊断 —— 出问题时能告诉用户到底为什么。
                proc.OutputDataReceived += (s, e) =>
                {
                    if (e.Data != null && errBuf.Length < 4000) errBuf.AppendLine(e.Data);
                };
                proc.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data != null && errBuf.Length < 4000) errBuf.AppendLine(e.Data);
                };
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                if (!WaitPort(port, 9000))
                {
                    res.Error = DescribeFailure(errBuf.ToString(), proc);
                    return res;
                }

                // 通过它查出口 IP。给两次机会：第一次可能撞上内核还没准备好
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    var json = CurlThroughProxy(port, timeoutMs / 2);
                    if (!string.IsNullOrEmpty(json))
                    {
                        var status = Util.JsonField(json, "status");
                        var ip = Util.JsonField(json, "query");
                        if ((status == null || status == "success") && !string.IsNullOrEmpty(ip))
                        {
                            res.Ok = true;
                            res.Ip = ip;
                            res.Country = Util.JsonField(json, "country") ?? "";
                            res.CountryCode = (Util.JsonField(json, "countryCode") ?? "").ToUpperInvariant();
                            res.City = Util.JsonField(json, "city") ?? "";
                            res.Isp = Util.JsonField(json, "isp") ?? "";
                            return res;
                        }
                    }
                    Thread.Sleep(800);
                }

                res.Error = "线路不通";
                return res;
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
                return res;
            }
            finally
            {
                res.ElapsedMs = (int)sw.ElapsedMilliseconds;
                try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
                try { if (proc != null) proc.Dispose(); } catch { }
                if (dir != null)
                {
                    Thread.Sleep(150);   // 给内核一点时间释放文件句柄
                    try { Directory.Delete(dir, true); } catch { }
                }
            }
        }

        /// <summary>把内核日志压成一句人话，别只丢一句「没起来」</summary>
        static string DescribeFailure(string log, Process proc)
        {
            if (proc != null && proc.HasExited)
            {
                var code = "内核启动就退出了";
                try { code += "（exit " + proc.ExitCode + "）"; } catch { }
                var why = FirstErrorLine(log);
                return why.Length > 0 ? code + "：" + why : code;
            }
            var f = FirstErrorLine(log);
            return f.Length > 0 ? "内核没起来：" + f : "内核没起来";
        }

        static string FirstErrorLine(string log)
        {
            if (string.IsNullOrEmpty(log)) return "";
            foreach (var line in log.Split('\n'))
            {
                var t = line.Trim();
                if (t.Length == 0) continue;
                var low = t.ToLowerInvariant();
                if (low.Contains("error") || low.Contains("fatal") || low.Contains("panic") ||
                    low.Contains("invalid") || low.Contains("cannot") || low.Contains("unsupported"))
                {
                    // 去掉时间戳前缀，只留判据
                    var idx = t.IndexOf("msg=", StringComparison.OrdinalIgnoreCase);
                    if (idx > 0) t = t.Substring(idx + 4).Trim('"', ' ');
                    return t.Length > 110 ? t.Substring(0, 110) + "…" : t;
                }
            }
            return "";
        }

        static string BuildConfig(string proxyYaml, int port)
        {
            // 节点片段从 config.yaml 原样搬过来，只把缩进统一成 2 空格
            var body = Reindent(proxyYaml);

            return
                "mixed-port: " + port + "\r\n" +
                "allow-lan: false\r\n" +
                "mode: rule\r\n" +
                "log-level: warning\r\n" +
                "ipv6: false\r\n" +
                "dns:\r\n" +
                "  enable: true\r\n" +
                "  ipv6: false\r\n" +
                "  enhanced-mode: normal\r\n" +
                "  nameserver:\r\n" +
                "    - system\r\n" +
                "proxies:\r\n" +
                body + "\r\n" +
                "rules:\r\n" +
                "  - MATCH,T\r\n";
        }

        /// <summary>
        /// 把一段 YAML 的最浅缩进拉到 2 空格，并保证节点名叫 T。
        ///
        /// ## 踩过的两个坑（都表现为「内核启动就退出」）
        ///
        /// 1. **不能把第一个 key 换成 name**
        ///
        ///    节点段不一定以 name 开头。实测「德国03推荐」是：
        ///        - client-fingerprint: "chrome"
        ///          name: "德国03推荐"
        ///          ...
        ///    如果无脑把第一行改成 `- name: "T"`，那个 `-` 就把 client-fingerprint
        ///    顶掉了，而后面每个 key 仍缩进 4 格 —— YAML 直接变成畸形，
        ///    内核报 `rules[0] [MATCH,T] error: proxy [T] not found`（因为它根本没解析出节点）。
        ///
        ///    正确做法：**保留 "- " 前缀原样，只把已有 name 那一行的值改成 T。**
        ///
        /// 2. **dialer-proxy 引用了别的节点**
        ///
        ///    机场的「链式代理」节点会写 `dialer-proxy: 韩国1090原生`，
        ///    单节点配置里没有那条，内核报 `proxy [T] dialer-proxy [韩国1090原生] not found`。
        ///    这种节点本质上依赖另一条线路，单独测不出来 —— 直接剔除 dialer-proxy
        ///    会让它变成普通节点（测的就不是它真实的链路了），所以干脆标出来跳过。
        /// </summary>
        static string Reindent(string block)
        {
            var lines = (block ?? "").Replace("\r\n", "\n").Split('\n');
            int min = int.MaxValue;
            foreach (var l in lines)
            {
                if (l.Trim().Length == 0) continue;
                int n = 0;
                while (n < l.Length && l[n] == ' ') n++;
                if (n < min) min = n;
            }
            if (min == int.MaxValue) min = 0;

            var sb = new StringBuilder();
            foreach (var l in lines)
            {
                if (l.Trim().Length == 0) continue;
                var s = l.Length >= min ? l.Substring(min) : l.Trim();

                // 只改 name 的值，绝不动 "- " 前缀和 key 顺序。
                //
                // 注意正则必须容忍前导空格：像「德国03推荐」那种节点，
                // name 不是第一个 key（第一行是 - client-fingerprint:），
                // 去掉公共缩进后它变成 "  name: ..."，用 ^name 匹配不到，
                // 节点名就没被改掉，而 rules 里写的还是 T —— 于是内核报
                // "proxy [T] not found"。（这个坑踩了两次）
                var lead = s.Substring(0, s.Length - s.TrimStart(' ').Length);
                var body = s.TrimStart(' ');

                if (Regex.IsMatch(body, @"^-\s*name\s*:"))
                    s = lead + "- name: \"T\"";
                else if (Regex.IsMatch(body, @"^name\s*:"))
                    s = lead + "name: \"T\"";

                sb.Append("  ").Append(s).Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>这条节点是不是依赖别的节点（dialer-proxy / 链式代理），单测测不出来</summary>
        public static string ChainedOn(string proxyYaml)
        {
            var m = Regex.Match(proxyYaml ?? "", @"dialer-proxy\s*:\s*""?([^""\r\n]*)""?");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        static string CurlThroughProxy(int port, int timeoutMs)
        {
            var curl = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe");
            var args = "-s -m " + Math.Max(3, timeoutMs / 1000) +
                       " --proxy \"http://127.0.0.1:" + port + "\" " +
                       "\"http://ip-api.com/json/?fields=status,query,country,countryCode,city,isp,as\"";
            var outp = Util.Run(curl, args, timeoutMs + 3000);
            if (string.IsNullOrEmpty(outp)) return null;
            outp = outp.Trim();
            return outp.StartsWith("{") ? outp : null;
        }

        static bool WaitPort(int port, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                try
                {
                    using (var c = new System.Net.Sockets.TcpClient())
                    {
                        var t = c.BeginConnect("127.0.0.1", port, null, null);
                        if (t.AsyncWaitHandle.WaitOne(200) && c.Connected) return true;
                    }
                }
                catch { }
                Thread.Sleep(150);
            }
            return false;
        }

        static int FindFreePort()
        {
            try
            {
                var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                l.Start();
                int p = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
                l.Stop();
                return p;
            }
            catch { return 17990; }
        }
    }
}
