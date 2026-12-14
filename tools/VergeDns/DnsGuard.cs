using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace ClashSwitch
{
    // Shared by the GUI and the standard-user logon helper. Only session DNS is changed.
    internal static class DnsGuard
    {
        internal static string Home = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "ClashSwitch", "VergeDnsPreview");
        static string FileAt(string name) { return Path.Combine(Home, name); }
        internal static bool Enabled
        {
            get { return !File.Exists(FileAt("disabled")); }
            set {
                Directory.CreateDirectory(Home);
                if (value) { File.Delete(FileAt("disabled")); Schedule(); }
                else File.WriteAllText(FileAt("disabled"), "");
            }
        }

        internal static void Schedule()
        {
            Directory.CreateDirectory(Home);
            File.WriteAllText(FileAt("request"), Guid.NewGuid().ToString("N"));
        }

        internal static string Latest()
        {
            try { return File.ReadAllText(FileAt("last.txt")).Trim(); }
            catch (IOException) { return ""; }
        }

        internal static void Report(string message)
        {
            Directory.CreateDirectory(Home);
            File.WriteAllText(FileAt("last.txt"), DateTime.Now.ToString("MM-dd HH:mm:ss  ") + message,
                new UTF8Encoding(false));
        }

        internal static FileStream TryLock(string name)
        {
            Directory.CreateDirectory(Home);
            try { return new FileStream(FileAt(name + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { return null; }
        }

        // Only accept the Verge layout tested on this PC. A dedicated resolver
        // must cover each proxy hostname so that encrypted DNS can use the proxy.
        internal static string Build(string yaml)
        {
            var dns = Regex.Match(yaml, @"(?m)^dns:\r?\n(?: .*(?:\n|$)|\r?\n)*").Value;
            if (!Regex.IsMatch(dns, @"(?m)^  enable: true\r?$") || !Regex.IsMatch(dns, @"(?m)^  nameserver:")
                || Regex.IsMatch(dns, @"(?m)^  fallback:(?! *\[\] *\r?$)") || Regex.IsMatch(yaml, @"(?m)^proxy-providers:"))
                throw new InvalidDataException("DNS 或订阅结构与已验证配置不同");
            var policy = Regex.Match(dns, @"(?m)^  nameserver-policy:\r?\n(?:    .*\n?)*").Value;
            var suffixes = Regex.Matches(policy, @"(?m)^    \+\.([\w.-]+):\r?\n    - https://")
                .Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            var proxies = Regex.Match(yaml, @"(?m)^proxies:\r?\n(?:[ -].*(?:\n|$)|\r?\n)*").Value;
            var servers = Regex.Matches(proxies, @"(?m)^(?:  |- )server: (\S+)\r?$");
            if (servers.Count == 0 || servers.Count != Regex.Matches(proxies, @"(?m)^- ").Count)
                throw new InvalidDataException("无法核对节点地址");
            foreach (Match m in servers) {
                string host = m.Groups[1].Value.Trim('"', '\'');
                IPAddress addr;
                if (!IPAddress.TryParse(host, out addr) && !suffixes.Any(s =>
                    host.Equals(s, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + s, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("部分节点缺少独立解析规则");
            }
            // Bind the four DNS upstreams to Singapore nodes only. Do not select
            // a different MATCH group or change where normal web traffic goes.
            var routes = Regex.Matches(proxies, @"(?m)^- name: ([^\r\n]+)\r?$").Cast<Match>()
                .Select(m => m.Groups[1].Value.Trim().Trim('"', '\''))
                .Where(n => Regex.IsMatch(n, @"新加坡|狮城|🇸🇬|\bSingapore\b|\bSG\d*\b", RegexOptions.IgnoreCase)
                    && !Regex.IsMatch(n, @"[#&?%\\]|香港|🇭🇰|🇨🇳|中国大陆|\bHK\d*\b|\bCN\d*\b", RegexOptions.IgnoreCase))
                .Distinct().OrderByDescending(n => n.Contains("专线")).Take(2).ToArray();
            if (routes.Length == 0)
                throw new InvalidDataException("没有可识别的新加坡 DNS 线路，已保留原配置");
            string ns = new JavaScriptSerializer().Serialize(
                Core.DnsEncrypted.Select((address, i) => address + "#" + routes[i % routes.Length]).ToArray());
            // In fake-IP mode the node can resolve a TCP destination a second time.
            // Keep the sniffed domain for rule matching, and connect to the locally resolved IP.
            var sniffer = Regex.Match(yaml, @"(?m)^sniffer:\r?\n(?: .*(?:\n|$)|\r?\n)*").Value;
            if (!Regex.IsMatch(sniffer, @"(?m)^  enable: true\r?$") ||
                !Regex.IsMatch(sniffer, @"(?m)^  parse-pure-ip: true\r?$") ||
                !Regex.IsMatch(sniffer, @"(?m)^    TLS:\r?$") ||
                !Regex.IsMatch(sniffer, @"(?m)^    HTTP:\r?$") ||
                Regex.IsMatch(sniffer, @"(?m)^    +override-destination: true\r?$"))
                throw new InvalidDataException("无法确认域名分流条件，保持现状");
            yaml = VergeRuntime.Update(yaml, "dns", new Dictionary<string,string> {
                {"nameserver", ns}, {"enhanced-mode", "normal"}
            });
            return VergeRuntime.Update(yaml, "sniffer", new Dictionary<string,string> {{"override-destination", "false"}});
        }

        internal sealed class Session
        {
            internal readonly string Source, Key;
            readonly int server;
            readonly bool automatic;
            internal Session(bool auto)
            {
                automatic = auto;
                Source = VergeRuntime.Source();
                var state = VergeRuntime.State(Source, out server);
                var tun = (Dictionary<string,object>)state["tun"];
                if (!(bool)tun["enable"] || !Regex.IsMatch(Source, @"(?m)^tun:\r?\n(?: .+\n)*?  enable: true\r?$"))
                    throw new InvalidDataException("TUN 未开启或与配置不一致，保持现状");
                if (!String.Equals(Convert.ToString(state["mode"]), "rule", StringComparison.OrdinalIgnoreCase) ||
                    !Regex.IsMatch(Source, @"(?m)^mode: rule\r?$") ||
                    !Regex.IsMatch(Source, @"(?m)^mixed-port: " + Convert.ToInt32(state["mixed-port"]) + @"\r?$"))
                    throw new InvalidDataException("规则模式或端口不一致，保持现状");
                Key = VergeRuntime.ConfigStamp(server);
            }
            internal void Validate(bool allowDisabled = false)
            {
                if (!allowDisabled && automatic && !Enabled) throw new InvalidOperationException("已暂停自动检测");
                var now = new Session(automatic);
                if (now.Key != Key || now.Source != Source)
                    throw new InvalidOperationException("检测期间内核或配置已变化");
            }
            internal void Send(string payload, bool rollback)
            {
                Validate(rollback);
                int confirmed;
                VergeRuntime.Request(Source, payload, out confirmed, server);
                if (confirmed != server) throw new IOException("内核已更换");
            }
            internal bool ApplyDns(string rollback)
            {
                string patch = Build(Source);
                using (var write = TryLock("update")) {
                    if (write == null) throw new InvalidOperationException("正在切换模式，稍后重试");
                    Send(patch, false);
                    try {
                        Thread.Sleep(2000);
                        Validate(true);
                        if (String.IsNullOrEmpty(Core.QueryIpOnly()) && String.IsNullOrEmpty(Core.QueryIpOnly()))
                            throw new IOException("出口不可用");
                        Validate(true);
                    } catch {
                        Send(rollback, true);
                        ClearApplied();
                        return false;
                    }
                    MarkApplied(Key);
                    return true;
                }
            }
        }

        static string Stats(DnsLeakProbe.Result r)
        {
            return "出口 " + (String.IsNullOrEmpty(r.UserCc) ? "未知" : r.UserCc.ToUpperInvariant()) +
                "，" + (String.IsNullOrEmpty(r.Detail) ? r.Counts : r.Detail);
        }

        internal static bool Check(bool automatic, Action<string> log)
        {
            using (var guard = TryLock("check")) {
                if (guard == null) { log("已有 DNS 检测在运行"); return false; }
                try {
                    if (automatic && !Enabled) return false;
                    var session = new Session(automatic);
                    Report("正在进行 8 轮 DNS 检测…");
                    var before = DnsLeakProbe.Run(log, 8);
                    log(Stats(before));
                    session.Validate();
                    if (!before.Conclusive) return Finish(log, "DNS 地区信息不足，未修改 · " + Stats(before), false);
                    if (!before.Leaked) return Finish(log, "DNS 地区通过 · " + Stats(before), true);
                    if (Applied(session.Key) && before.CoreClean)
                        return Finish(log, "已提交新加坡线路，内核地区通过，其他路径未通过 · " + Stats(before), false);
                    if (String.IsNullOrEmpty(before.UserIp))
                        return Finish(log, "DNS 地区未通过，无法验证出口连通性，未更改 · " + Stats(before), false);
                    log("检测到大陆或香港解析器，改用新加坡加密 DNS 解析目标地址，保留原有分流规则。");
                    Report("已发现大陆或香港解析器，正在切换 DNS 并复测…");
                    if (!session.ApplyDns(session.Source))
                        return Finish(log, "修复后连接异常，已回退内存调整", false);
                    var after = DnsLeakProbe.Run(log, 8);
                    session.Validate(true);
                    if (!after.Conclusive) return Finish(log, "已提交修复，复测数据不足 · " + Stats(after), false);
                    if (after.Leaked) return Finish(log, "复测仍有大陆或香港解析器 · " + Stats(after), false);
                    return Finish(log, "已修复 · " + Stats(before) + " → " + Stats(after), true);
                } catch (InvalidDataException e) { return Finish(log, e.Message, false); }
                catch (InvalidOperationException e) { return Finish(log, e.Message, false); }
                catch (Exception) { return Finish(log, "DNS 检测未完成，请检查 Verge 内核及网络状态", false); }
            }
        }

        static bool Finish(Action<string> log, string text, bool ok)
        {
            Report(text);
            log(text);
            return ok;
        }

        internal static void MarkApplied(string stamp) { File.WriteAllText(FileAt("applied"), "SG-local-DoT/" + stamp); }

        internal static bool Applied(string stamp)
        {
            try { return File.ReadAllText(FileAt("applied")) == "SG-local-DoT/" + stamp; }
            catch (IOException) { return false; }
        }

        internal static void ClearApplied() { if (File.Exists(FileAt("applied"))) File.Delete(FileAt("applied")); }

        internal static string Generation()
        {
            int session;
            using (var self = Process.GetCurrentProcess()) session = self.SessionId;
            string host = "", kernel = "";
            foreach (string name in new[]{"clash-verge", "verge-mihomo", "verge-mihomo-alpha"})
                foreach (var p in Process.GetProcessesByName(name)) using (p) {
                    // Session 0 is only a wake-up signal. Request checks the actual
                    // connected pipe PID and service parent before sending anything.
                    if (name != "clash-verge" && p.SessionId == 0) {
                        if (kernel != "") return null;
                        kernel = "service-" + p.Id;
                        continue;
                    }
                    if (p.SessionId != session) continue;
                    var path = VergeRuntime.Image(p.Id);
                    if (String.IsNullOrEmpty(path)) continue;
                    var id = p.Id + "-" + p.StartTime.ToUniversalTime().Ticks;
                    if (name == "clash-verge") {
                        if (host != "") return null;
                        host = id;
                        Core.ClashExe = path;
                    } else if (host != "" && String.Equals(Path.GetDirectoryName(path), Path.GetDirectoryName(Core.ClashExe),
                                                          StringComparison.OrdinalIgnoreCase)) {
                        if (kernel != "") return null;
                        kernel = id;
                    }
                }
            if (host == "" || kernel == "") return null;
            return host + "/" + kernel + "/" + File.GetLastWriteTimeUtc(FileAt("request")).Ticks;
        }

        internal sealed class Watcher
        {
            string generation;
            DateTime due;
            int attempts;
            internal void Tick(string current, DateTime now, Func<bool> run)
            {
                if (current == null || current != generation) {
                    generation = current;
                    due = now.AddSeconds(8);
                    attempts = 0;
                    return;
                }
                if (now < due || attempts >= 3) return;
                attempts++;
                var start = DateTime.UtcNow;
                if (run()) attempts = 3;
                else due = now.Add(DateTime.UtcNow - start).AddSeconds(attempts * 45);
            }
        }
#if DNS_GUARD
        // The service can reload a subscription without changing either process ID.
        // Observe metadata only. Watcher.Tick coalesces successive writes into one run.
        internal static string WatchKey()
        {
            string processes = Generation();
            if (processes == null) return null;
            string runtime = Path.Combine(Core.ConfigDir, "clash-verge.yaml");
            if (!File.Exists(runtime)) return null;
            return processes + "/" + File.GetLastWriteTimeUtc(runtime).Ticks + "/"
                + File.GetLastWriteTimeUtc(Path.Combine(Core.ConfigDir, "profiles.yaml")).Ticks;
        }

        static void Main(string[] args)
        {
            if (args.Length != 1 || !new[]{"--check","--repair-sg","--watch-sg"}.Contains(args[0])) {
                Console.WriteLine("Usage: VergeDns.exe --check | --repair-sg | --watch-sg");
                Environment.ExitCode = 64;
                return;
            }
            Core.ConfigDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), VergeRuntime.Folder);
            if (args[0] == "--check") {
                var result = DnsLeakProbe.Run(Console.WriteLine, 8);
                Console.WriteLine(result.Verdict);
                Environment.ExitCode = result.Leaked ? 2 : result.Conclusive ? 0 : 1;
                return;
            }
            if (args[0] == "--repair-sg") {
                Environment.ExitCode = Check(false, Console.WriteLine) ? 0 : 1;
                return;
            }
            using (var single = TryLock("watcher")) {
                if (single == null) return;
                var watcher = new Watcher();
                while (true) {
                    try { watcher.Tick(Enabled ? WatchKey() : null, DateTime.UtcNow, () => Check(true, line => { })); }
                    catch (Exception) { Thread.Sleep(3000); }
                    Thread.Sleep(3000);
                }
            }
        }
#endif
    }
}
