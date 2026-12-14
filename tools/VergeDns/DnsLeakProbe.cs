using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace ClashSwitch
{
    // Separate tokens keep the kernel, Windows and real HTTPS observations independent.
    // A resolver may serve several paths. Count its IP only once in the combined verdict.
    internal static class DnsLeakProbe
    {
        static readonly string[] Paths = { "内核", "Windows", "网页" };

        [DllImport("dnsapi.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int DnsQuery_W(string name, ushort type, uint flags, IntPtr extra, out IntPtr records, IntPtr reserved);
        [DllImport("dnsapi.dll", ExactSpelling=true)]
        static extern void DnsRecordListFree(IntPtr records, int freeType);

        static void ProbeWindows(string host)
        {
            IntPtr records;
            // TXT avoids the synthetic A answer in fake-IP mode. No multicast or NetBIOS.
            DnsQuery_W(host + ".", 16, 0x18C8, IntPtr.Zero, out records, IntPtr.Zero);
            if (records != IntPtr.Zero) DnsRecordListFree(records, 1);
        }

        public class Result
        {
            public string UserIp = "";
            public string UserCountry = "";
            public string UserCc = "";
            public List<Resolver> Resolvers = new List<Resolver>();
            public bool RequireCore;
            public bool Complete {
                get { return Paths.All(p => (p == "内核" && !RequireCore) || Resolvers.Exists(x => x.Via.Contains(p))); }
            }
            public bool CoreClean {
                get { return Resolvers.Exists(x => x.Via.Contains("内核")) &&
                    !Resolvers.Exists(x => x.Via.Contains("内核") && (x.Excluded || !x.Known)); }
            }
            public bool Leaked { get { return Resolvers.Exists(x => x.Excluded); } }
            public bool Conclusive {
                get { return Leaked || (Complete && Resolvers.Count > 0 && Resolvers.TrueForAll(x => x.Known)); }
            }
            public string Counts {
                get {
                    return "共 " + Resolvers.Count + " 个解析器，大陆 " + Resolvers.FindAll(x => x.IsCn).Count +
                        "，香港 " + Resolvers.FindAll(x => x.IsHk).Count +
                        "，未知 " + Resolvers.FindAll(x => !x.Known).Count;
                }
            }
            internal void Evaluate()
            {
                Verdict = Leaked ? "DNS 地区不符合要求" : Conclusive ? "DNS 地区检查通过" : "DNS 地区无法确认";
                Detail = Counts + " · " + String.Join("，", Paths.Where(p => p != "内核" || RequireCore).Select(p => {
                    var seen = Resolvers.FindAll(x => x.Via.Contains(p));
                    return p + (seen.Count == 0 ? "无数据" : " " + seen.Count + " 个（大陆 " +
                        seen.FindAll(x => x.IsCn).Count + "，香港 " + seen.FindAll(x => x.IsHk).Count + "）");
                }));
            }
            public string Verdict = "";
            public string Detail = "";
        }

        public class Resolver
        {
            public string Ip = "", Via = "";
            public string Country = "";
            public string City = "";
            public string Isp = "";
            public string Cc = "";
            public bool IsCn { get { return String.Equals(Cc, "cn", StringComparison.OrdinalIgnoreCase); } }
            public bool IsHk { get { return String.Equals(Cc, "hk", StringComparison.OrdinalIgnoreCase); } }
            public bool Excluded { get { return IsCn || IsHk; } }
            public bool Known {
                get {
                    if (!Regex.IsMatch(Cc ?? "", @"^[a-zA-Z]{2}$")) return false;
                    try {
                        var region = new System.Globalization.RegionInfo(Cc.ToUpperInvariant());
                        return String.Equals(region.TwoLetterISORegionName, Cc, StringComparison.OrdinalIgnoreCase);
                    } catch (ArgumentException) { return false; }
                }
            }
        }

        /// <summary>跑一次 DNS 泄露检测。rounds=5 快速，8 深度。</summary>
        public static Result Run(Action<string> log, int rounds = 5)
        {
            var r = new Result();

            // 边界检查：rounds < 1 时不会发出任何查询，
            // 但后面的轮询还要白等 6 秒。直接夹到合理范围。
            if (rounds < 1) rounds = 1;
            if (rounds > 20) rounds = 20;

            // ---- 1. 出口 IP ----
            log("  [1/4] 查出口 IP");
            r.UserIp = Core.QueryIpOnly() ?? "";
            var geo = String.IsNullOrEmpty(r.UserIp) ? new Dictionary<string,object>() : GeoLookup(r.UserIp);
            r.UserCountry = GetStr(geo, "country");
            r.UserCc = (GetStr(geo, "country_code") ?? "").Trim().ToLowerInvariant();
            if (String.IsNullOrEmpty(r.UserIp)) log("    出口未知，继续检测实际 DNS 解析器");
            else log("    " + r.UserIp + "  " + r.UserCountry + "  " + GetStr(geo, "city"));

            string source = null;
            r.RequireCore = VergeRuntime.Active;
            if (r.RequireCore) {
                try { source = VergeRuntime.Source(); } catch (Exception) { log("    未能读取内核配置"); }
            }
            var tokens = Paths.Select(p => RandomToken(24)).ToArray();
            var samples = new List<string>[Paths.Length];
            log("  [2/4] 分路检测 DNS（" + rounds + " 轮）");
            Parallel.For(0, Paths.Length, path => {
                samples[path] = new List<string>();
                if (path == 0 && source == null) return;
                if (path == 1) {
                    // Negative TXT answers can keep the Windows resolver waiting for retries.
                    // Overlap at most eight independent queries, and collect their full observations.
                    for (int first = 1; first <= rounds; first += 8) {
                        var tasks = Enumerable.Range(first, Math.Min(8, rounds - first + 1)).Select(i =>
                            Task.Factory.StartNew(() => ProbeWindows(tokens[path] + "-" + i + ".d.ip.net.coffee"),
                                System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
                        try { Task.WaitAll(tasks); } catch (AggregateException) { break; }
                    }
                } else for (int i = 1; i <= rounds; i++) {
                    var host = tokens[path] + "-" + i + ".d.ip.net.coffee";
                    try {
                        if (path == 0) VergeRuntime.ProbeDns(source, host);
                        else TryTrigger("https://" + host + "/pixel.gif?_=" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    } catch (Exception) { break; }
                    if (i < rounds) System.Threading.Thread.Sleep(600);
                }
                System.Threading.Thread.Sleep(2000);
                samples[path] = PollResult(tokens[path], 3);
            });
            log("  [3/4] 汇总各路径的解析器记录");
            var servers = samples.SelectMany(list => list).Distinct().ToList();

            if (servers.Count == 0)
            {
                log("    未收集到解析器 —— DNS 可能已加密（DoH/DoT），或域名被拦截");
                r.Verdict = "没有解析器记录，无法判断";
                r.Detail = "可能已加密或域名被拦截";
                return r;
            }

            log("    收集到 " + servers.Count + " 个");

            // ---- 4. 查归属地 ----
            log("  [4/4] 查询归属地");
            var results = new Resolver[servers.Count];
            System.Threading.Tasks.Parallel.For(0, servers.Count,
                new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
            {
                var ip = servers[i];
                var g = GeoLookup(ip);
                results[i] = new Resolver
                {
                    Ip = ip,
                    Via = String.Join("/", Paths.Where((p, j) => samples[j].Contains(ip))),
                    Country = GetStr(g, "country") ?? "?",
                    City = GetStr(g, "city") ?? "?",
                    Isp = GetStr(g, "isp") ?? "?",
                    Cc = (GetStr(g, "country_code") ?? "").Trim().ToLowerInvariant(),
                };
            });
            r.Resolvers.AddRange(results);

            r.Evaluate();
            log("    " + r.Detail);
            return r;
        }

        // -----------------------------------------------------------------
        // 触发 DNS
        // -----------------------------------------------------------------

        /// <summary>
        /// 访问一个 URL，只要能触发 DNS 解析就算成功。
        ///
        /// pixel.gif 返回 404 是正常的 —— 此时 DNS 已经解析过了。
        /// 所以这里用 Core.HttpGet 并把任何异常都吞掉：
        ///   解析成功但 404 → 抛异常，但 DNS 已记录 ✓
        ///   解析失败        → 抛异常，没触发（静默忽略，可能域名被墙）
        /// 两种情况都不影响整体判定，区别只在服务端有没有收到查询。
        /// </summary>
        static void TryTrigger(string url)
        {
            try { Core.HttpGet(url, 4000); }
            catch { }
        }

        // -----------------------------------------------------------------
        // 读结果
        // -----------------------------------------------------------------

        static List<string> PollResult(string token, int attempts)
        {
            for (int a = 0; a < attempts; a++)
            {
                try
                {
                    var json = Core.HttpGet("https://ip.net.coffee/api/dns/result/" + token, 8000);
                    var list = Util.JsonStringArray(json, "dns_servers");
                    list.RemoveAll(ip => !Util.IsIp(ip) || IpRisk.IsPrivateAddress(ip));
                    if (list.Count > 0) return list;
                }
                catch { }

                if (a < attempts - 1) System.Threading.Thread.Sleep(2000);
            }
            return new List<string>();
        }



        // -----------------------------------------------------------------
        // 查归属地
        // -----------------------------------------------------------------

        /// <summary>
        /// 查一个 IP 的归属地。失败返回 null。
        ///
        /// 用 Util.ParseJson（完整的 JavaScriptSerializer）而不是自己写正则抠字段 ——
        /// 正则版会把嵌套对象里的字段也当成顶层字段，而且不处理转义。
        /// </summary>
        static Dictionary<string, object> GeoLookup(string ip)
        {
            try
            {
                var json = Core.HttpGet("https://ip.net.coffee/api/geoip/" + ip, 8000);
                return Util.ParseJson(json);
            }
            catch { return null; }
        }

        static string GetStr(Dictionary<string, object> d, string key)
        {
            return Util.FirstOf(d, key);
        }

        /// <summary>
        /// 生成随机 token。
        ///
        /// 用 RNGCryptoServiceProvider 而不是 new Random()：
        /// .NET Framework 的 Random 默认用 Environment.TickCount 做种子，
        /// 精度约 15ms。短时间内连续调用会得到**完全相同**的序列，
        /// 导致两次检测用同一个 token，服务端记录混在一起。
        /// </summary>
        static string RandomToken(int len)
        {
            const string chars = "abcdefghijklmnopqrstuvwxyz0123456789";
            var buf = new byte[len];
            using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider())
                rng.GetBytes(buf);

            var sb = new StringBuilder(len);
            for (int i = 0; i < len; i++) sb.Append(chars[buf[i] % chars.Length]);
            return sb.ToString();
        }
    }
}
