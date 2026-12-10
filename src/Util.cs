using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ClashSwitch
{
    /// <summary>
    /// 全项目共用的底层工具。
    ///
    /// ## 为什么要有这个文件
    ///
    /// 重构前，同样的功能散落在各处：
    ///
    ///   · 「从 JSON 里取一个字符串字段」有 5 套实现
    ///     （GetJsonStr / S / Str / ParseFlatJson / ParseStringArray）
    ///   · 「IPv4 正则」写了 4 遍
    ///   · JavaScriptSerializer 实例化了 4 次
    ///   · HTTP GET 写了 2 遍
    ///
    /// 合并到这里，改一处就全改，也不会出现「一个修了另一个没修」。
    ///
    /// ## 设计原则
    ///
    /// 这里的每个方法都必须对**任何输入**都不抛异常（返回 null / false / 空集合），
    /// 因为调用方大多是「探测多个数据源，失败就换下一个」的场景，
    /// 不该在每个调用点都写 try-catch。
    /// </summary>
    internal static class Util
    {
        // -----------------------------------------------------------------
        // 正则常量 —— 之前散落 4 处，写法还不完全一样
        // -----------------------------------------------------------------

        /// <summary>IPv4 地址（只做格式校验，不做范围校验）</summary>
        public static readonly Regex ReIpv4 =
            new Regex(@"^\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}$", RegexOptions.Compiled);

        /// <summary>IPv6 地址（粗略：含冒号且只含十六进制字符和冒号）</summary>
        public static readonly Regex ReIpv6 =
            new Regex(@"^[0-9a-fA-F:]{3,45}$", RegexOptions.Compiled);

        /// <summary>两位国家代码</summary>
        public static readonly Regex ReCountryCode =
            new Regex("^[A-Za-z]{2}$", RegexOptions.Compiled);

        /// <summary>任意 IP（v4 或 v6）</summary>
        public static bool IsIp(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            if (ReIpv4.IsMatch(s)) return true;
            return s.IndexOf(':') >= 0 && ReIpv6.IsMatch(s);
        }

        // -----------------------------------------------------------------
        // JSON —— 一套实现，替代原来的 5 套
        // -----------------------------------------------------------------

        static readonly System.Web.Script.Serialization.JavaScriptSerializer _ser =
            new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        /// <summary>
        /// 把 JSON 反序列化成字典。失败返回 null。
        /// 复用同一个 Serializer 实例（线程安全性：只读用法是安全的）。
        /// </summary>
        public static Dictionary<string, object> ParseJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return _ser.Deserialize<Dictionary<string, object>>(json); }
            catch { return null; }
        }

        /// <summary>
        /// 从 JSON 字符串里直接抠一个字段值（不完整解析，适合大 JSON 里只取一个字段）。
        ///
        /// 同时支持字符串值和数字值：
        ///   {"asn": 16509}      → "16509"
        ///   {"country": "JP"}   → "JP"
        ///
        /// 这是原来 IpRisk.S() 的逻辑，现在全项目共用。
        /// </summary>
        public static string JsonField(string json, string key)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key)) return null;

            var k = Regex.Escape(key);

            // 字符串值（处理转义）
            var m = Regex.Match(json, "\"" + k + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (m.Success) return Unescape(m.Groups[1].Value);

            // 数字值
            m = Regex.Match(json, "\"" + k + "\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?)");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>把对象序列化回 JSON（往返测试用）</summary>
        public static string SerializeJson(object o)
        {
            try { return _ser.Serialize(o); }
            catch { return null; }
        }

        /// <summary>从 JSON 里取布尔字段</summary>
        public static bool JsonBool(string json, string key)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key)) return false;
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)");
            return m.Success && m.Groups[1].Value == "true";
        }

        /// <summary>
        /// 从 JSON 里取字符串数组。支持 ["a","b"] 这种形式。
        /// 替代原来的 DnsLeakProbe.ParseStringArray。
        /// </summary>
        public static List<string> JsonStringArray(string json, string key)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key)) return list;

            var m = Regex.Match(json,
                "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            if (!m.Success) return list;

            foreach (Match x in Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\""))
                list.Add(x.Groups[1].Value);
            return list;
        }

        /// <summary>
        /// 从 JSON 里取一个嵌套对象（如 "connection": {...}）的原始文本。
        /// 用于 IpRisk 取 ipwho.is 的 connection / timezone 子对象。
        /// </summary>
        public static string JsonObject(string json, string key)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key)) return null;
            var m = Regex.Match(json,
                "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\{(.*?)\\}", RegexOptions.Singleline);
            return m.Success ? m.Groups[1].Value : null;
        }

        static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            return s.Replace("\\\"", "\"").Replace("\\\\", "\\")
                    .Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\t", "\t");
        }

        /// <summary>
        /// 在一组候选 key 里找第一个非空值。
        /// 替代原来的 ExtractIp / ExtractCountry / ExtractCity 三个方法。
        /// </summary>
        public static string FirstOf(Dictionary<string, object> obj, params string[] keys)
        {
            if (obj == null) return null;
            foreach (var k in keys)
            {
                object v;
                if (!obj.TryGetValue(k, out v) || v == null) continue;
                var s = v as string;
                if (!string.IsNullOrEmpty(s)) return s;
            }
            return null;
        }

        // -----------------------------------------------------------------
        // 进程
        // -----------------------------------------------------------------

        /// <summary>
        /// 跑一个隐藏进程，返回 stdout + stderr。失败返回空字符串，不抛异常。
        ///
        /// 用 ReadToEndAsync 而不是同步 ReadToEnd —— 同步读在输出超过
        /// 管道缓冲区（约 4KB）时会死锁：子进程等缓冲区腾空，父进程等子进程退出。
        /// </summary>
        public static string Run(string exe, string args, int timeoutMs = 15000)
        {
            Process p = null;
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                p = Process.Start(psi);

                // 用同步 ReadToEnd 在独立线程上读，而不是 ReadToEndAsync。
                //
                // 【为什么 —— 实测 2026-12-10】
                //
                // 原来用 ReadToEndAsync，但超时分支里直接 return 了，
                // 那两个未完成的 Task 还挂在管道上。
                //
                // 后果：进程退出时 Environment.Exit 会等这些未完成的
                // 异步 I/O 关闭句柄，实测阻塞 21 秒。
                // 连 Environment.FailFast 都被拖住。
                //
                // 同步 ReadToEnd 配 IsBackground 线程则干净：
                // 线程被进程退出直接终止，不留悬空句柄。
                var sb = new StringBuilder();
                var readOut = new System.Threading.Thread(() =>
                {
                    try { sb.Append(p.StandardOutput.ReadToEnd()); } catch { }
                });
                readOut.IsBackground = true;
                readOut.Start();

                var errSb = new StringBuilder();
                var readErr = new System.Threading.Thread(() =>
                {
                    try { errSb.Append(p.StandardError.ReadToEnd()); } catch { }
                });
                readErr.IsBackground = true;
                readErr.Start();

                if (!p.WaitForExit(timeoutMs))
                {
                    try
                    {
                        p.Kill();
                        p.WaitForExit(1500);
                    }
                    catch { }
                    return "";
                }

                // 子进程已退出，等读线程收尾（最多再等 500ms）
                try { readOut.Join(500); } catch { }
                try { readErr.Join(500); } catch { }

                sb.Append(errSb);
                return sb.ToString();
            }
            catch { return ""; }
            finally
            {
                // 显式关闭三个句柄：进程、stdout 管道、stderr 管道。
                // 不关的话 CLR 退出时要自己等，就是那 21 秒的来源。
                if (p != null)
                {
                    try { p.Dispose(); } catch { }
                }
            }
        }

        /// <summary>跑一个隐藏进程，不关心输出</summary>
        public static void RunQuiet(string exe, string args, int timeoutMs = 15000)
        {
            Run(exe, args, timeoutMs);
        }



        // -----------------------------------------------------------------
        // 文件
        // -----------------------------------------------------------------

        /// <summary>读文本，失败返回 null</summary>
        public static string ReadFile(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null; }
            catch { return null; }
        }

        /// <summary>写文本（UTF-8 无 BOM），失败返回 false</summary>
        public static bool WriteFile(string path, string content)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(path, content ?? "", new UTF8Encoding(false));
                return true;
            }
            catch { return false; }
        }

        /// <summary>复制文件做备份（.bak-时间戳），失败静默</summary>
        public static void Backup(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                File.Copy(path, path + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
            }
            catch { }
        }

        // -----------------------------------------------------------------
        // 字符串
        // -----------------------------------------------------------------

        /// <summary>超长就截断加省略号</summary>
        public static string Truncate(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= n ? s : s.Substring(0, n) + "…";
        }

        /// <summary>
        /// 隐藏 IP 的后半部分。
        ///
        /// IPv4：203.0.113.45 → 203.0.*.*
        /// IPv6：2001:db8:1234:... → 2001:****
        ///
        /// IPv6 只留第一组 —— 原来的实现留前 8 个字符，
        /// 但那已经能看出机房归属，等于没隐藏。
        ///
        /// 注释里的例子一律用 RFC 5737 / RFC 3849 的保留段
        /// （192.0.2.x / 198.51.100.x / 203.0.113.x / 2001:db8::），
        /// 不要写真实地址 —— 这个仓库是公开的。
        /// </summary>
        public static string MaskIp(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return "";

            if (ip.IndexOf(':') >= 0)
            {
                var i = ip.IndexOf(':');
                return (i > 0 ? ip.Substring(0, i) : ip) + ":****";
            }

            var parts = ip.Split('.');
            if (parts.Length == 4) return parts[0] + "." + parts[1] + ".*.*";

            return Truncate(ip, 20);
        }
    }
}
