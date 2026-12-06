// Clash 一键切换 —— 中文 GUI 版
//
// 编译：见 build.ps1（用 Windows 自带的 csc.exe，无需安装任何东西）
// 依赖：仅 .NET Framework 4.x（Windows 10/11 自带）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClashSwitch
{
    // =====================================================================
    // 数据模型
    // =====================================================================

    public class ExitInfo
    {
        public bool Ok;
        public string Ip = "";
        public string Country = "";
        public string City = "";
        public string Timezone = "";
        public string Source = "";
        public string Reason = "";
        public string Detail = "";
        public string Hint = "";
        public long IpMs;    // 取 IP 阶段耗时
        public long GeoMs;   // 查地理位置阶段耗时
    }

    public enum SwitchMode { Proxy, Local }

    public class SwitchOptions
    {
        public bool SkipTimezone;
        public bool SkipLanguage;
        public bool LangHttpOnly;
        public bool SkipRestart;
        public string ManualCountry;
    }

    // =====================================================================
    // 核心逻辑
    // =====================================================================

    public static class Core
    {
        public static string ClashExe;
        public static string ConfigDir;
        public static string SppPath;
        public static string ProfileDir;

        public static readonly string[] DnsEncrypted = { "tls://1.1.1.1", "tls://8.8.8.8", "tls://1.0.0.1", "tls://8.8.4.4" };
        public static readonly string[] DnsDomestic = { "223.5.5.5", "119.29.29.29" };
        public static readonly string[] DnsBootstrap = { "223.5.5.5", "119.29.29.29" };

        // ---------------- 时区映射（170 条） ----------------
        public static readonly Dictionary<string, string> TzMap =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Asia/Tokyo", "Tokyo Standard Time" },
            { "Asia/Seoul", "Korea Standard Time" },
            { "Asia/Pyongyang", "North Korea Standard Time" },
            { "Asia/Shanghai", "China Standard Time" },
            { "Asia/Chongqing", "China Standard Time" },
            { "Asia/Harbin", "China Standard Time" },
            { "Asia/Urumqi", "Central Asia Standard Time" },
            { "Asia/Hong_Kong", "China Standard Time" },
            { "Asia/Macau", "China Standard Time" },
            { "Asia/Taipei", "Taipei Standard Time" },
            { "Asia/Singapore", "Singapore Standard Time" },
            { "Asia/Kuala_Lumpur", "Singapore Standard Time" },
            { "Asia/Manila", "Singapore Standard Time" },
            { "Asia/Brunei", "Singapore Standard Time" },
            { "Asia/Jakarta", "SE Asia Standard Time" },
            { "Asia/Pontianak", "SE Asia Standard Time" },
            { "Asia/Bangkok", "SE Asia Standard Time" },
            { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" },
            { "Asia/Saigon", "SE Asia Standard Time" },
            { "Asia/Phnom_Penh", "SE Asia Standard Time" },
            { "Asia/Vientiane", "SE Asia Standard Time" },
            { "Asia/Yangon", "Myanmar Standard Time" },
            { "Asia/Rangoon", "Myanmar Standard Time" },
            { "Asia/Dhaka", "Bangladesh Standard Time" },
            { "Asia/Kathmandu", "Nepal Standard Time" },
            { "Asia/Colombo", "Sri Lanka Standard Time" },
            { "Asia/Kolkata", "India Standard Time" },
            { "Asia/Calcutta", "India Standard Time" },
            { "Asia/Karachi", "Pakistan Standard Time" },
            { "Asia/Tashkent", "West Asia Standard Time" },
            { "Asia/Almaty", "Central Asia Standard Time" },
            { "Asia/Bishkek", "Central Asia Standard Time" },
            { "Asia/Dushanbe", "West Asia Standard Time" },
            { "Asia/Ashgabat", "West Asia Standard Time" },
            { "Asia/Kabul", "Afghanistan Standard Time" },
            { "Asia/Tehran", "Iran Standard Time" },
            { "Asia/Dubai", "Arabian Standard Time" },
            { "Asia/Muscat", "Arabian Standard Time" },
            { "Asia/Riyadh", "Arab Standard Time" },
            { "Asia/Kuwait", "Arab Standard Time" },
            { "Asia/Qatar", "Arab Standard Time" },
            { "Asia/Bahrain", "Arab Standard Time" },
            { "Asia/Baghdad", "Arabic Standard Time" },
            { "Asia/Amman", "Jordan Standard Time" },
            { "Asia/Beirut", "Syria Standard Time" },
            { "Asia/Damascus", "Syria Standard Time" },
            { "Asia/Jerusalem", "Israel Standard Time" },
            { "Asia/Tel_Aviv", "Israel Standard Time" },
            { "Asia/Istanbul", "Turkey Standard Time" },
            { "Europe/Istanbul", "Turkey Standard Time" },
            { "Asia/Tbilisi", "Georgian Standard Time" },
            { "Asia/Yerevan", "Caucasus Standard Time" },
            { "Asia/Baku", "Azerbaijan Standard Time" },
            { "Asia/Yekaterinburg", "Ekaterinburg Standard Time" },
            { "Asia/Omsk", "Omsk Standard Time" },
            { "Asia/Novosibirsk", "N. Central Asia Standard Time" },
            { "Asia/Krasnoyarsk", "North Asia Standard Time" },
            { "Asia/Irkutsk", "North Asia East Standard Time" },
            { "Asia/Yakutsk", "Yakutsk Standard Time" },
            { "Asia/Vladivostok", "Vladivostok Standard Time" },
            { "Asia/Magadan", "Magadan Standard Time" },
            { "Asia/Kamchatka", "Russia Time Zone 11" },
            { "Asia/Ulaanbaatar", "Ulaanbaatar Standard Time" },
            { "Europe/London", "GMT Standard Time" },
            { "Europe/Dublin", "GMT Standard Time" },
            { "Europe/Lisbon", "GMT Standard Time" },
            { "Atlantic/Canary", "GMT Standard Time" },
            { "Europe/Paris", "Romance Standard Time" },
            { "Europe/Madrid", "Romance Standard Time" },
            { "Europe/Barcelona", "Romance Standard Time" },
            { "Europe/Brussels", "Romance Standard Time" },
            { "Europe/Monaco", "Romance Standard Time" },
            { "Europe/Amsterdam", "W. Europe Standard Time" },
            { "Europe/Berlin", "W. Europe Standard Time" },
            { "Europe/Zurich", "W. Europe Standard Time" },
            { "Europe/Vienna", "W. Europe Standard Time" },
            { "Europe/Rome", "W. Europe Standard Time" },
            { "Europe/Luxembourg", "W. Europe Standard Time" },
            { "Europe/Oslo", "W. Europe Standard Time" },
            { "Europe/Stockholm", "W. Europe Standard Time" },
            { "Europe/Copenhagen", "W. Europe Standard Time" },
            { "Europe/Prague", "Central Europe Standard Time" },
            { "Europe/Budapest", "Central Europe Standard Time" },
            { "Europe/Belgrade", "Central Europe Standard Time" },
            { "Europe/Bratislava", "Central Europe Standard Time" },
            { "Europe/Ljubljana", "Central Europe Standard Time" },
            { "Europe/Warsaw", "Central European Standard Time" },
            { "Europe/Zagreb", "Central European Standard Time" },
            { "Europe/Sarajevo", "Central European Standard Time" },
            { "Europe/Skopje", "Central European Standard Time" },
            { "Europe/Podgorica", "Central European Standard Time" },
            { "Europe/Tirane", "Central European Standard Time" },
            { "Europe/Athens", "GTB Standard Time" },
            { "Europe/Bucharest", "GTB Standard Time" },
            { "Europe/Sofia", "FLE Standard Time" },
            { "Europe/Helsinki", "FLE Standard Time" },
            { "Europe/Kiev", "FLE Standard Time" },
            { "Europe/Kyiv", "FLE Standard Time" },
            { "Europe/Riga", "FLE Standard Time" },
            { "Europe/Tallinn", "FLE Standard Time" },
            { "Europe/Vilnius", "FLE Standard Time" },
            { "Europe/Chisinau", "E. Europe Standard Time" },
            { "Europe/Minsk", "Belarus Standard Time" },
            { "Europe/Moscow", "Russian Standard Time" },
            { "Europe/Simferopol", "Russian Standard Time" },
            { "Europe/Volgograd", "Volgograd Standard Time" },
            { "Europe/Samara", "Russia Time Zone 3" },
            { "Europe/Malta", "W. Europe Standard Time" },
            { "Europe/Reykjavik", "Greenwich Standard Time" },
            { "Atlantic/Reykjavik", "Greenwich Standard Time" },
            { "America/New_York", "Eastern Standard Time" },
            { "America/Toronto", "Eastern Standard Time" },
            { "America/Detroit", "Eastern Standard Time" },
            { "America/Montreal", "Eastern Standard Time" },
            { "America/Chicago", "Central Standard Time" },
            { "America/Winnipeg", "Central Standard Time" },
            { "America/Mexico_City", "Central Standard Time (Mexico)" },
            { "America/Denver", "Mountain Standard Time" },
            { "America/Edmonton", "Mountain Standard Time" },
            { "America/Phoenix", "US Mountain Standard Time" },
            { "America/Los_Angeles", "Pacific Standard Time" },
            { "America/Vancouver", "Pacific Standard Time" },
            { "America/Tijuana", "Pacific Standard Time (Mexico)" },
            { "America/Anchorage", "Alaskan Standard Time" },
            { "Pacific/Honolulu", "Hawaiian Standard Time" },
            { "America/Halifax", "Atlantic Standard Time" },
            { "America/St_Johns", "Newfoundland Standard Time" },
            { "America/Sao_Paulo", "E. South America Standard Time" },
            { "America/Rio_de_Janeiro", "E. South America Standard Time" },
            { "America/Buenos_Aires", "Argentina Standard Time" },
            { "America/Argentina/Buenos_Aires", "Argentina Standard Time" },
            { "America/Santiago", "Pacific SA Standard Time" },
            { "America/Lima", "SA Pacific Standard Time" },
            { "America/Bogota", "SA Pacific Standard Time" },
            { "America/Caracas", "Venezuela Standard Time" },
            { "America/La_Paz", "SA Western Standard Time" },
            { "America/Montevideo", "Montevideo Standard Time" },
            { "America/Asuncion", "Paraguay Standard Time" },
            { "America/Panama", "SA Pacific Standard Time" },
            { "America/Costa_Rica", "Central America Standard Time" },
            { "America/Guatemala", "Central America Standard Time" },
            { "America/Havana", "Cuba Standard Time" },
            { "America/Santo_Domingo", "SA Western Standard Time" },
            { "America/Puerto_Rico", "SA Western Standard Time" },
            { "Australia/Sydney", "AUS Eastern Standard Time" },
            { "Australia/Melbourne", "AUS Eastern Standard Time" },
            { "Australia/Canberra", "AUS Eastern Standard Time" },
            { "Australia/Hobart", "Tasmania Standard Time" },
            { "Australia/Brisbane", "E. Australia Standard Time" },
            { "Australia/Adelaide", "Cen. Australia Standard Time" },
            { "Australia/Darwin", "AUS Central Standard Time" },
            { "Australia/Perth", "W. Australia Standard Time" },
            { "Pacific/Auckland", "New Zealand Standard Time" },
            { "Pacific/Fiji", "Fiji Standard Time" },
            { "Pacific/Guam", "West Pacific Standard Time" },
            { "Pacific/Port_Moresby", "West Pacific Standard Time" },
            { "Pacific/Noumea", "Central Pacific Standard Time" },
            { "Pacific/Tongatapu", "Tonga Standard Time" },
            { "Pacific/Apia", "Samoa Standard Time" },
            { "Africa/Cairo", "Egypt Standard Time" },
            { "Africa/Johannesburg", "South Africa Standard Time" },
            { "Africa/Lagos", "W. Central Africa Standard Time" },
            { "Africa/Nairobi", "E. Africa Standard Time" },
            { "Africa/Casablanca", "Morocco Standard Time" },
            { "Africa/Accra", "Greenwich Standard Time" },
            { "Africa/Algiers", "W. Central Africa Standard Time" },
            { "Africa/Tunis", "W. Central Africa Standard Time" },
            { "UTC", "UTC" },
            { "Etc/UTC", "UTC" },
            { "Etc/GMT", "UTC" },
        };

        // ---------------- 语言映射（143 条） ----------------
        public static readonly Dictionary<string, string> CountryLang =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "JP", "ja" }, { "KR", "ko" }, { "KP", "ko" }, { "CN", "zh-CN" },
            { "HK", "zh-HK" }, { "MO", "zh-MO" }, { "TW", "zh-TW" }, { "MN", "mn" },
            { "SG", "en-SG" }, { "MY", "ms" }, { "TH", "th" }, { "VN", "vi" },
            { "ID", "id" }, { "PH", "en-PH" }, { "BN", "ms" }, { "KH", "km" },
            { "LA", "lo" }, { "MM", "my" },
            { "IN", "en-IN" }, { "PK", "ur" }, { "BD", "bn" }, { "LK", "si" },
            { "NP", "ne" }, { "BT", "dz" }, { "MV", "dv" }, { "AF", "fa" },
            { "KZ", "kk" }, { "UZ", "uz" }, { "KG", "ky" }, { "TJ", "tg" }, { "TM", "tk" },
            { "AE", "ar" }, { "SA", "ar" }, { "QA", "ar" }, { "KW", "ar" }, { "BH", "ar" },
            { "OM", "ar" }, { "IQ", "ar" }, { "JO", "ar" }, { "LB", "ar" }, { "SY", "ar" },
            { "YE", "ar" }, { "PS", "ar" }, { "IL", "he" }, { "TR", "tr" }, { "IR", "fa" },
            { "GE", "ka" }, { "AM", "hy" }, { "AZ", "az" },
            { "GB", "en-GB" }, { "IE", "en-IE" }, { "FR", "fr" }, { "DE", "de" }, { "AT", "de" },
            { "CH", "de" }, { "LI", "de" }, { "NL", "nl" }, { "BE", "nl" }, { "LU", "lb" },
            { "ES", "es" }, { "PT", "pt" }, { "IT", "it" }, { "MT", "mt" }, { "GR", "el" },
            { "CY", "el" }, { "SE", "sv" }, { "NO", "nb" }, { "DK", "da" }, { "FI", "fi" },
            { "IS", "is" }, { "PL", "pl" }, { "CZ", "cs" }, { "SK", "sk" }, { "HU", "hu" },
            { "RO", "ro" }, { "BG", "bg" }, { "HR", "hr" }, { "SI", "sl" }, { "RS", "sr" },
            { "BA", "bs" }, { "ME", "sr" }, { "MK", "mk" }, { "AL", "sq" }, { "RU", "ru" },
            { "UA", "uk" }, { "BY", "be" }, { "MD", "ro" }, { "LT", "lt" }, { "LV", "lv" },
            { "EE", "et" },
            { "US", "en-US" }, { "CA", "en-CA" }, { "MX", "es-MX" },
            { "GT", "es" }, { "CR", "es" }, { "PA", "es" }, { "CU", "es" }, { "DO", "es" },
            { "PR", "es" }, { "HN", "es" }, { "SV", "es" }, { "NI", "es" }, { "BZ", "en" },
            { "JM", "en" }, { "TT", "en" }, { "HT", "fr" },
            { "BR", "pt-BR" }, { "AR", "es-AR" }, { "CL", "es-CL" }, { "CO", "es-CO" }, { "PE", "es-PE" },
            { "VE", "es-VE" }, { "EC", "es" }, { "BO", "es" }, { "PY", "es" }, { "UY", "es" },
            { "GY", "en" }, { "SR", "nl" },
            { "AU", "en-AU" }, { "NZ", "en-NZ" }, { "FJ", "en-FJ" }, { "PG", "en-PG" },
            { "GU", "en-GU" }, { "NC", "fr" }, { "WS", "sm" }, { "TO", "to" },
            { "ZA", "en-ZA" }, { "EG", "ar" }, { "NG", "en-NG" }, { "KE", "sw" }, { "ET", "am" },
            { "GH", "en-GH" }, { "TZ", "sw" }, { "UG", "sw" }, { "MA", "ar" }, { "DZ", "ar" },
            { "TN", "ar" }, { "LY", "ar" }, { "SN", "fr" }, { "CI", "fr" }, { "CM", "fr" },
            { "MU", "en" }, { "MG", "mg" },
        };

        // =================================================================
        // 初始化：探测路径
        // =================================================================
        public static void Initialize(Action<string> log = null)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 16;

            LoadSettings();

            ClashExe = FindClashExe();
            ConfigDir = FindConfigDir();
            if (ConfigDir != null)
            {
                SppPath = Path.Combine(ConfigDir, "shared_preferences.json");
                ProfileDir = Path.Combine(ConfigDir, "profiles");
            }
            if (log != null)
            {
                log("Clash 程序: " + (ClashExe ?? "未找到"));
                log("配置目录:   " + (ConfigDir ?? "未找到"));
            }
        }

        public static string FindClashExe()
        {
            // 1. 运行中的进程
            string[] procNames = { "MyClash", "clash-verge", "Clash for Windows", "clash", "mihomo-party", "ClashMetaForWindows" };
            foreach (var name in procNames)
            {
                try
                {
                    var procs = Process.GetProcessesByName(name);
                    foreach (var p in procs)
                    {
                        try
                        {
                            var path = p.MainModule.FileName;
                            if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
                        }
                        catch { }
                        finally { p.Dispose(); }
                    }
                }
                catch { }
            }

            // 2. 常见安装位置
            string[] candidates =
            {
                @"D:\Clash\Clash Plus\MyClash.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\clash-verge\Clash Verge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Clash Verge\Clash Verge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Clash Verge\Clash Verge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Clash for Windows\Clash for Windows.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\mihomo-party\Mihomo Party.exe"),
            };
            foreach (var c in candidates)
            {
                if (File.Exists(c)) return c;
            }

            // 3. 注册表
            string[] regKeys =
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
            };
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (var sub in regKeys)
                {
                    try
                    {
                        using (var key = root.OpenSubKey(sub))
                        {
                            if (key == null) continue;
                            foreach (var name in key.GetSubKeyNames())
                            {
                                try
                                {
                                    using (var app = key.OpenSubKey(name))
                                    {
                                        if (app == null) continue;
                                        var display = app.GetValue("DisplayName") as string;
                                        if (display == null) continue;
                                        if (!Regex.IsMatch(display, "Clash|Mihomo", RegexOptions.IgnoreCase)) continue;

                                        foreach (var field in new[] { "DisplayIcon", "InstallLocation" })
                                        {
                                            var v = app.GetValue(field) as string;
                                            if (string.IsNullOrEmpty(v)) continue;
                                            var m = Regex.Match(v, "^\"?([^\",]+\\.exe)");
                                            if (m.Success)
                                            {
                                                var path = m.Groups[1].Value.Trim('"');
                                                if (File.Exists(path)) return path;
                                            }
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        public static string FindConfigDir()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var candidates = new[]
            {
                Path.Combine(appData, "Clash Plus", "Clash Plus"),
                Path.Combine(appData, "clash-verge"),
                Path.Combine(appData, "io.github.clash-verge-rev.clash-verge-rev"),
                Path.Combine(appData, "mihomo-party"),
                Path.Combine(appData, "Clash for Windows"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "clash"),
            };
            foreach (var c in candidates)
            {
                if (Directory.Exists(c)) return c;
            }
            return null;
        }

        public static bool IsElevated()
        {
            try
            {
                var id = WindowsIdentity.GetCurrent();
                var pr = new WindowsPrincipal(id);
                return pr.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        // =================================================================
        // 设置持久化（目前只有一项：是否隐藏出口 IP）
        // =================================================================
        public static bool HideExitIp;

        static string SettingsPath()
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ClashSwitch");
            return Path.Combine(dir, "settings.ini");
        }

        public static void LoadSettings()
        {
            try
            {
                var p = SettingsPath();
                if (!File.Exists(p)) return;
                foreach (var line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    var i = line.IndexOf('=');
                    if (i <= 0) continue;
                    var k = line.Substring(0, i).Trim();
                    var v = line.Substring(i + 1).Trim();
                    if (k == "hide_exit_ip")
                        HideExitIp = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                }
            }
            catch { }
        }

        public static void SaveSettings()
        {
            try
            {
                var p = SettingsPath();
                var dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var sb = new StringBuilder();
                sb.AppendLine("hide_exit_ip=" + (HideExitIp ? "1" : "0"));
                File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        // 隐藏时保持位数，让人看不出真实网段
        public static string MaskIp(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return "";
            if (!HideExitIp) return ip;
            return "***.***.***.***";
        }

        // =================================================================
        // 出口信息探测（7 个 IP 源 + 6 个地理源）
        // =================================================================
        // -----------------------------------------------------------------
        // 出口探测
        //
        // 关键优化：多数地理 API 支持「不带 IP」查询，会返回你自己这个请求的
        // IP + 归属地。所以一次请求就能拿到两样东西，不用先查 IP 再查封位置。
        //
        // 实测（2026-12-06，国内直连）：
        //   分两段串行 —— 取 IP 3534 ms + 查位置 551 ms = 4085 ms
        //   合并成一次并发 —— 约 1 秒
        // 原因是 7 个 IP 源同时做 TLS 握手抢带宽，反而比单次请求慢得多。
        // -----------------------------------------------------------------
        public static ExitInfo GetExitInfo(string manualIp = null, string manualCountry = null)
        {
            var result = new ExitInfo();
            var sw = Stopwatch.StartNew();

            // ---- 手动指定国家：只查 IP，不查地理 ----
            if (!string.IsNullOrEmpty(manualCountry))
            {
                result.Ip = string.IsNullOrEmpty(manualIp) ? QueryIpOnly() : manualIp;
                result.IpMs = sw.ElapsedMilliseconds;
                result.Ok = true;
                result.Country = manualCountry.ToUpper();
                result.City = "?";
                result.Timezone = "";
                result.Source = "手动指定";
                return result;
            }

            // ---- 首选：一次请求拿 IP + 位置 ----
            var combined = QueryCombined(manualIp, sw);
            if (combined != null) return combined;

            // ---- 兜底：分段查 ----
            var ip = manualIp ?? QueryIpOnly();
            result.IpMs = sw.ElapsedMilliseconds;
            if (string.IsNullOrEmpty(ip))
            {
                result.Ok = false;
                result.Reason = "取不到出口 IP";
                result.Detail = "所有 IP 源都失败";
                result.Hint = "代理没开？或者网络不通。可以手动指定国家。";
                return result;
            }
            result.Ip = ip;

            var geo = QueryGeo(ip);
            result.GeoMs = sw.ElapsedMilliseconds - result.IpMs;
            if (geo != null)
            {
                geo.IpMs = result.IpMs;
                geo.GeoMs = result.GeoMs;
                return geo;
            }

            result.Ok = false;
            result.Reason = "取到 IP 但查不到地理位置";
            result.Detail = "所有地理源都失败";
            result.Hint = "可以手动指定国家代码（如 JP / US / DE）";
            return result;
        }

        // 从字典里按多个候选键名找 IP 字段
        static string ExtractIp(Dictionary<string, object> obj)
        {
            foreach (var k in new[] { "ip", "query", "ipAddress", "ip_address", "IPv4" })
            {
                var v = GetStr(obj, k);
                if (!string.IsNullOrEmpty(v) && Regex.IsMatch(v, @"^\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}$"))
                    return v;
            }
            return null;
        }

        static string ExtractTz(Dictionary<string, object> obj)
        {
            var rawTz = GetVal(obj, "timezone");
            if (rawTz is string) return (string)rawTz;
            if (rawTz is Dictionary<string, object>)
                return GetStr((Dictionary<string, object>)rawTz, "id");
            var alt = GetStr(obj, "timeZone");
            if (!string.IsNullOrEmpty(alt)) return alt;
            return GetStr(obj, "time_zone");
        }

        static string ExtractCountry(Dictionary<string, object> obj)
        {
            foreach (var k in new[] { "country_code", "countryCode", "country_code2", "country" })
            {
                var v = GetStr(obj, k);
                if (string.IsNullOrEmpty(v)) continue;
                if (v.Length == 2 && Regex.IsMatch(v, "^[A-Za-z]{2}$")) return v.ToUpper();
            }
            // freeipapi 用 countryName，没有代码；ipwho.is 有 country_code
            return null;
        }

        static string ExtractCity(Dictionary<string, object> obj)
        {
            foreach (var k in new[] { "city", "region", "region_name", "regionName" })
            {
                var v = GetStr(obj, k);
                if (!string.IsNullOrEmpty(v)) return v;
            }
            return "?";
        }

        // 一次请求同时拿 IP 和位置。成功返回 ExitInfo，全失败返回 null。
        static ExitInfo QueryCombined(string knownIp, Stopwatch sw)
        {
            // 带已知 IP 时就不该走这条路（要查的是指定 IP，不是自己）
            bool self = string.IsNullOrEmpty(knownIp);

            var sources = new[]
            {
                new { Name = "ipinfo.io", Url = self ? "https://ipinfo.io/json" : "https://ipinfo.io/" + knownIp + "/json" },
                new { Name = "ipwho.is",  Url = self ? "https://ipwho.is/" : "https://ipwho.is/" + knownIp },
                new { Name = "ip-api",    Url = self
                        ? "http://ip-api.com/json/?fields=status,country,countryCode,city,timezone,query"
                        : "http://ip-api.com/json/" + knownIp + "?fields=status,country,countryCode,city,timezone,query" },
                new { Name = "geojs",     Url = self
                        ? "https://get.geojs.io/v1/ip/geo.json"
                        : "https://get.geojs.io/v1/ip/geo/" + knownIp + ".json" },
                new { Name = "ipapi.co",  Url = self ? "https://ipapi.co/json/" : "https://ipapi.co/" + knownIp + "/json/" },
            };

            var hits = new List<ExitInfo>();
            var gate = new object();
            var errs = new System.Collections.Concurrent.ConcurrentBag<string>();

            var tasks = sources.Select(src => Task.Run(() =>
            {
                try
                {
                    var json = HttpGet(src.Url, 5000);
                    var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                    Dictionary<string, object> obj;
                    try { obj = ser.Deserialize<Dictionary<string, object>>(json); }
                    catch { errs.Add(src.Name + ": JSON 解析失败"); return; }
                    if (obj == null) { errs.Add(src.Name + ": 空响应"); return; }

                    var status = GetStr(obj, "status");
                    if (!string.IsNullOrEmpty(status) && status != "success")
                    {
                        errs.Add(src.Name + ": status=" + status);
                        return;
                    }

                    var ipGot = knownIp;
                    if (string.IsNullOrEmpty(ipGot)) ipGot = ExtractIp(obj);
                    var cc = ExtractCountry(obj);
                    var tz = ExtractTz(obj);

                    if (string.IsNullOrEmpty(ipGot)) { errs.Add(src.Name + ": 无 IP"); return; }
                    if (string.IsNullOrEmpty(cc) && string.IsNullOrEmpty(tz))
                    {
                        errs.Add(src.Name + ": 无地理字段");
                        return;
                    }

                    lock (gate)
                    {
                        hits.Add(new ExitInfo
                        {
                            Ok = true,
                            Ip = ipGot,
                            Country = cc ?? "",
                            City = ExtractCity(obj),
                            Timezone = tz ?? "",
                            Source = src.Name,
                        });
                    }
                }
                catch (Exception ex)
                {
                    var msg = ex.Message;
                    if (msg.Contains("429")) errs.Add(src.Name + ": 429 限流");
                    else if (msg.Contains("403")) errs.Add(src.Name + ": 403 拒绝");
                    else errs.Add(src.Name + ": " + Truncate(msg, 30));
                }
            })).ToArray();

            // 拿到第一个有效结果就返回，不等剩下的
            for (int waited = 0; waited < 5500; waited += 80)
            {
                lock (gate)
                {
                    if (hits.Count > 0)
                    {
                        var best = hits
                            .OrderByDescending(h => string.IsNullOrEmpty(h.Timezone) ? 0 : 1)
                            .ThenByDescending(h => string.IsNullOrEmpty(h.Country) ? 0 : 1)
                            .First();
                        best.IpMs = 0;
                        best.GeoMs = 0;
                        best.IpMs = sw.ElapsedMilliseconds;
                        return best;
                    }
                }
                Thread.Sleep(80);
            }
            return null;
        }

        // 只查 IP
        static string QueryIpOnly()
        {
            var sources = new[]
            {
                "https://icanhazip.com",
                "https://ipinfo.io/ip",
                "https://api.ip.sb/ip",
                "https://ifconfig.me/ip",
                "https://checkip.amazonaws.com",
                "https://api.ipify.org",
            };

            var hit = new string[1];
            var tasks = sources.Select(url => Task.Run(() =>
            {
                if (Volatile.Read(ref hit[0]) != null) return;
                try
                {
                    var raw = HttpGet(url, 5000).Trim();
                    if (Regex.IsMatch(raw, @"^\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}$"))
                        Interlocked.CompareExchange(ref hit[0], raw, null);
                }
                catch { }
            })).ToArray();

            for (int waited = 0; waited < 5500 && hit[0] == null; waited += 80)
                Thread.Sleep(80);

            return hit[0];
        }

        // 只查地理位置
        static ExitInfo QueryGeo(string ip)
        {
            var sources = new[]
            {
                new { Name = "ip-api",    Url = "http://ip-api.com/json/" + ip + "?fields=status,country,countryCode,city,timezone" },
                new { Name = "ipwho.is",  Url = "https://ipwho.is/" + ip },
                new { Name = "geojs",     Url = "https://get.geojs.io/v1/ip/geo/" + ip + ".json" },
                new { Name = "ipinfo.io", Url = "https://ipinfo.io/" + ip + "/json" },
            };

            var hits = new List<ExitInfo>();
            var gate = new object();

            var tasks = sources.Select(src => Task.Run(() =>
            {
                try
                {
                    var json = HttpGet(src.Url, 5000);
                    var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                    var obj = ser.Deserialize<Dictionary<string, object>>(json);
                    if (obj == null) return;

                    var status = GetStr(obj, "status");
                    if (!string.IsNullOrEmpty(status) && status != "success") return;

                    var cc = ExtractCountry(obj);
                    var tz = ExtractTz(obj);
                    if (string.IsNullOrEmpty(cc) && string.IsNullOrEmpty(tz)) return;

                    lock (gate)
                    {
                        hits.Add(new ExitInfo
                        {
                            Ok = true,
                            Ip = ip,
                            Country = cc ?? "",
                            City = ExtractCity(obj),
                            Timezone = tz ?? "",
                            Source = src.Name,
                        });
                    }
                }
                catch { }
            })).ToArray();

            for (int waited = 0; waited < 5200; waited += 80)
            {
                lock (gate)
                {
                    if (hits.Count > 0)
                        return hits.OrderByDescending(h => string.IsNullOrEmpty(h.Timezone) ? 0 : 1).First();
                }
                Thread.Sleep(80);
            }
            return null;
        }


        static object GetVal(Dictionary<string, object> obj, string key)
        {
            if (obj == null) return null;
            object v;
            return obj.TryGetValue(key, out v) ? v : null;
        }

        static string GetStr(Dictionary<string, object> obj, string key)
        {
            var v = GetVal(obj, key);
            if (v == null) return null;
            var s = v as string;
            return s;
        }

        // JavaScriptSerializer 在泛型与非泛型模式下，JSON 数组会变成不同类型：
        //   DeserializeObject  -> object[]
        //   Deserialize<Dict>  -> List<object> / ArrayList
        // 所以不能写 `as object[]`，必须按 IEnumerable 统一处理。
        public static string[] ToStrArray(object v)
        {
            if (v == null) return null;
            var s = v as string;
            if (s != null) return new[] { s };
            var ie = v as System.Collections.IEnumerable;
            if (ie == null) return null;
            var list = new List<string>();
            foreach (var item in ie)
                list.Add(item == null ? "" : item.ToString());
            return list.ToArray();
        }

        public static Dictionary<string, object> AsDict(object v)
        {
            return v as Dictionary<string, object>;
        }

        // -----------------------------------------------------------------
        // 读 Clash 配置的 dns / tun 两段
        //
        // 结构：shared_preferences.json
        //         └─ "flutter.config" : JSON 字符串
        //              └─ patchClashConfig
        //                   ├─ dns
        //                   └─ tun
        //
        // 用泛型和非泛型两种方式都试一遍 —— 它们对嵌套对象/数组产出的
        // 具体类型不一样，单靠一种偶尔会拿不到值。
        // -----------------------------------------------------------------
        static bool TryReadClashSections(out Dictionary<string, object> dns,
                                         out Dictionary<string, object> tun,
                                         out string error)
        {
            dns = null;
            tun = null;
            error = "";

            Dictionary<string, object> outer, inner;
            if (!TryReadClashDoc(out outer, out inner, out error)) return false;

            object ccRaw;
            if (!inner.TryGetValue("patchClashConfig", out ccRaw))
            {
                error = "没有 patchClashConfig";
                return false;
            }
            var cc = AsDict(ccRaw);
            if (cc == null) { error = "patchClashConfig 不是对象"; return false; }

            object d, t;
            if (cc.TryGetValue("dns", out d)) dns = AsDict(d);
            if (cc.TryGetValue("tun", out t)) tun = AsDict(t);
            return true;
        }

        // 读出「外层 JSON + 内层 flutter.config」
        static bool TryReadClashDoc(out Dictionary<string, object> outer,
                                    out Dictionary<string, object> inner,
                                    out string error)
        {
            outer = null;
            inner = null;
            error = "";

            if (string.IsNullOrEmpty(SppPath) || !File.Exists(SppPath))
            {
                error = "找不到配置文件";
                return false;
            }

            var raw = File.ReadAllText(SppPath, Encoding.UTF8);
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

            try { outer = ser.Deserialize<Dictionary<string, object>>(raw); } catch { }
            if (outer == null)
            {
                try { outer = ser.DeserializeObject(raw) as Dictionary<string, object>; }
                catch (Exception ex)
                {
                    error = "外层 JSON 解析失败: " + Truncate(ex.Message, 40);
                    return false;
                }
            }
            if (outer == null) { error = "外层不是对象"; return false; }

            object innerRaw;
            if (!outer.TryGetValue("flutter.config", out innerRaw))
            {
                error = "没有 flutter.config";
                return false;
            }
            var innerStr = innerRaw as string;
            if (string.IsNullOrEmpty(innerStr))
            {
                error = "flutter.config 不是字符串";
                return false;
            }

            try { inner = ser.Deserialize<Dictionary<string, object>>(innerStr); } catch { }
            if (inner == null)
            {
                try { inner = ser.DeserializeObject(innerStr) as Dictionary<string, object>; }
                catch (Exception ex)
                {
                    error = "内层 JSON 解析失败: " + Truncate(ex.Message, 40);
                    return false;
                }
            }
            if (inner == null) { error = "内层不是对象"; return false; }
            return true;
        }

        // HttpWebRequest 默认走 WebRequest.DefaultWebProxy，而后者在 IE 设置里启用了
        // 「自动检测设置」时会去试 WPAD，白白等 2~5 秒。
        // 实测：PowerShell 的 Invoke-WebRequest 从 ipinfo 拿 IP 只要 813ms，
        // 而默认配置的 HttpWebRequest 要 5 秒以上 —— 就是这个自动探测。
        //
        // 所以这里自己读注册表：有代理就用，没有就明确直连，不做自动探测。
        static IWebProxy _cachedProxy;
        static bool _proxyResolved;

        public static IWebProxy GetExplicitProxy()
        {
            if (_proxyResolved) return _cachedProxy;
            _proxyResolved = true;

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key != null)
                    {
                        var enable = key.GetValue("ProxyEnable");
                        var server = key.GetValue("ProxyServer") as string;

                        if (enable != null && Convert.ToInt32(enable) != 0 && !string.IsNullOrEmpty(server))
                        {
                            // 单协议形式 127.0.0.1:7877
                            // 多协议形式 http=..;https=.. —— 这种交给 WebProxy 自己解析
                            _cachedProxy = new WebProxy("http://" + server);
                        }
                    }
                }
            }
            catch { }

            return _cachedProxy;   // null 表示直连
        }

        public static void ResetProxyCache()
        {
            _cachedProxy = null;
            _proxyResolved = false;
        }

        static string HttpGet(string url, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "ClashSwitch/1.1";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.AllowAutoRedirect = true;
            req.KeepAlive = true;
            req.Proxy = GetExplicitProxy();   // 关键：绕开 WPAD 自动探测
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        static string Truncate(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= n ? s : s.Substring(0, n) + "…";
        }

        // =================================================================
        // Clash 配置读写
        // =================================================================
        public static bool WriteClashConfig(SwitchMode mode, Action<string> log)
        {
            if (string.IsNullOrEmpty(SppPath) || !File.Exists(SppPath))
            {
                log("找不到 shared_preferences.json，跳过 Clash 配置");
                return false;
            }

            try
            {
                Dictionary<string, object> outer, inner;
                string err;
                if (!TryReadClashDoc(out outer, out inner, out err))
                {
                    log("读配置失败: " + err);
                    return false;
                }

                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

                if (!inner.ContainsKey("patchClashConfig") || AsDict(inner["patchClashConfig"]) == null)
                {
                    inner["patchClashConfig"] = new Dictionary<string, object>();
                }
                var cc = AsDict(inner["patchClashConfig"]);

                // 确保 dns / tun 段存在
                if (!cc.ContainsKey("dns") || AsDict(cc["dns"]) == null)
                    cc["dns"] = new Dictionary<string, object>();
                if (!cc.ContainsKey("tun") || AsDict(cc["tun"]) == null)
                    cc["tun"] = new Dictionary<string, object>();

                var dns = AsDict(cc["dns"]);
                var tun = AsDict(cc["tun"]);

                if (mode == SwitchMode.Proxy)
                {
                    tun["enable"] = true;
                    tun["stack"] = "gvisor";
                    tun["auto-route"] = true;
                    dns["nameserver"] = DnsEncrypted;
                    dns["proxy-server-nameserver"] = new[] { DnsEncrypted[0], DnsEncrypted[1] };
                    dns["fallback"] = new string[0];
                    dns["default-nameserver"] = DnsBootstrap;
                    dns["nameserver-policy"] = new Dictionary<string, object>
                    {
                        { "+.internal.crop.com", "10.0.0.1" }
                    };
                    dns["fallback-filter"] = new Dictionary<string, object>
                    {
                        { "ipcidr", new[] { "240.0.0.0/4", "0.0.0.0/32" } }
                    };
                    dns["respect-rules"] = true;
                    dns["ipv6"] = false;
                }
                else
                {
                    tun["enable"] = false;
                    dns["nameserver"] = DnsDomestic;
                    dns["proxy-server-nameserver"] = DnsDomestic;
                    dns["fallback"] = new string[0];
                    dns["default-nameserver"] = DnsBootstrap;
                    dns.Remove("nameserver-policy");
                    dns["fallback-filter"] = new Dictionary<string, object>
                    {
                        { "geoip", true },
                        { "geoip-code", "CN" },
                        { "ipcidr", new[] { "240.0.0.0/4" } }
                    };
                    dns["ipv6"] = false;
                }

                // 写回
                outer["flutter.config"] = ser.Serialize(inner);
                var newRaw = ser.Serialize(outer);

                // 备份
                var bak = SppPath + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                try { File.Copy(SppPath, bak, true); } catch { }

                File.WriteAllText(SppPath, newRaw, new UTF8Encoding(false));
                log("Clash 配置已写入（" + (mode == SwitchMode.Proxy ? "proxy" : "local") + "）");
                return true;
            }
            catch (Exception ex)
            {
                log("写 Clash 配置失败: " + ex.Message);
                return false;
            }
        }

        // =================================================================
        // 系统时区
        // =================================================================
        public static bool SetSystemTimezone(string iana, Action<string> log)
        {
            if (string.IsNullOrEmpty(iana))
            {
                log("没有时区信息，跳过");
                return false;
            }

            string winId = null;
            string source = "映射表";

            string mapped;
            if (TzMap.TryGetValue(iana, out mapped)) winId = mapped;
            else
            {
                // .NET 直接识别（Win11 / .NET 6+）
                try
                {
                    var tzi = TimeZoneInfo.FindSystemTimeZoneById(iana);
                    winId = tzi.Id;
                    source = "系统直接识别";
                }
                catch { }
            }

            if (string.IsNullOrEmpty(winId))
            {
                log("时区 " + iana + " 无法映射到 Windows 时区");
                return false;
            }

            var current = TimeZoneInfo.Local.Id;
            if (current == winId)
            {
                log("系统时区已是 " + winId + "，无需修改");
                return true;
            }

            if (!IsElevated())
            {
                log("改时区需要管理员权限（" + current + " → " + winId + "）");
                return false;
            }

            try
            {
                // tzutil 是 Windows 自带的时区工具
                var psi = new ProcessStartInfo("tzutil.exe", "/s \"" + winId + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(15000);
                    if (p.ExitCode != 0)
                    {
                        var err = p.StandardError.ReadToEnd();
                        log("tzutil 失败: " + Truncate(err, 80));
                        return false;
                    }
                }
                log("时区 → " + winId + "  [" + iana + " / " + source + "]");
                return true;
            }
            catch (Exception ex)
            {
                log("改时区失败: " + ex.Message);
                return false;
            }
        }

        // =================================================================
        // 浏览器语言
        // =================================================================
        class BrowserPaths
        {
            public string Name;
            public string Pref;
            public string State;
        }

        static BrowserPaths GetBrowserPaths()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var list = new[]
            {
                new BrowserPaths
                {
                    Name = "Chrome",
                    Pref = Path.Combine(local, @"Google\Chrome\User Data\Default\Preferences"),
                    State = Path.Combine(local, @"Google\Chrome\User Data\Local State")
                },
                new BrowserPaths
                {
                    Name = "Edge",
                    Pref = Path.Combine(local, @"Microsoft\Edge\User Data\Default\Preferences"),
                    State = Path.Combine(local, @"Microsoft\Edge\User Data\Local State")
                },
            };
            foreach (var b in list)
            {
                if (File.Exists(b.Pref) || File.Exists(b.State)) return b;
            }
            return null;
        }

        // 从 JSON 文本里读字符串字段（不解析整个文件，避免 234KB 往返风险）
        static string GetJsonStr(string json, string name)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var m = Regex.Match(json, "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return null;
            return Regex.Unescape(m.Groups[1].Value);
        }

        static string SetJsonStr(string json, string name, string value, string container)
        {
            var fieldRe = "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"";
            var escValue = value.Replace("\\", "\\\\").Replace("\"", "\\\"");
            var newField = "\"" + name + "\":\"" + escValue + "\"";

            if (Regex.IsMatch(json, fieldRe))
                return new Regex(fieldRe).Replace(json, newField.Replace("$", "$$"), 1);

            var containerRe = "\"" + Regex.Escape(container) + "\"\\s*:\\s*\\{";
            var cm = Regex.Match(json, containerRe);
            if (!cm.Success)
            {
                var idx = json.LastIndexOf('}');
                if (idx < 0) return json;
                return json.Substring(0, idx) + ",\"" + container + "\":{" + newField + "}" + json.Substring(idx);
            }

            var at = cm.Index + cm.Length;
            var rest = json.Substring(at).TrimStart();
            var sep = rest.StartsWith("}") ? "" : ",";
            return json.Substring(0, at) + newField + sep + json.Substring(at);
        }

        static string RemoveJsonStr(string json, string name)
        {
            var fieldRe = "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"";
            if (!Regex.IsMatch(json, fieldRe)) return json;

            var after = new Regex("(" + fieldRe + "\\s*,\\s*)").Replace(json, "", 1);
            if (after != json) return after;
            after = new Regex("(,\\s*" + fieldRe + ")").Replace(json, "", 1);
            if (after != json) return after;
            return new Regex(fieldRe).Replace(json, "\"" + name + "\":\"\"", 1);
        }

        public static bool StopBrowsers(Action<string> log)
        {
            var procs = new List<Process>();
            foreach (var n in new[] { "chrome", "msedge" })
            {
                try { procs.AddRange(Process.GetProcessesByName(n)); } catch { }
            }
            if (procs.Count == 0) return true;

            log("关闭浏览器（" + procs.Count + " 个进程）…");
            foreach (var p in procs)
            {
                try { p.Kill(); } catch { }
                finally { p.Dispose(); }
            }
            for (int i = 0; i < 10; i++)
            {
                Thread.Sleep(1000);
                var alive = Process.GetProcessesByName("chrome").Length + Process.GetProcessesByName("msedge").Length;
                if (alive == 0) return true;
            }
            return false;
        }

        public static bool SetBrowserLanguage(string lang, bool httpOnly, Action<string> log)
        {
            var paths = GetBrowserPaths();
            if (paths == null)
            {
                log("没找到 Chrome / Edge 配置，跳过");
                return false;
            }

            if (!StopBrowsers(log))
            {
                log("浏览器没能完全关闭，改了会被覆盖");
                return false;
            }

            // accept_languages 只写纯语言代码，浏览器自己算 q 值
            string accept;
            if (lang.Contains("-")) accept = lang + ",en";
            else accept = lang + ",en-US,en";
            if (lang == "en-US") accept = "en-US,en";
            if (lang == "en") accept = "en";

            try
            {
                if (File.Exists(paths.Pref))
                {
                    var pref = File.ReadAllText(paths.Pref, Encoding.UTF8);
                    try { File.Copy(paths.Pref, paths.Pref + ".bak", true); } catch { }
                    pref = SetJsonStr(pref, "accept_languages", accept, "intl");
                    pref = SetJsonStr(pref, "selected_languages", accept, "intl");
                    File.WriteAllText(paths.Pref, pref, new UTF8Encoding(false));
                    log("Preferences.accept_languages = " + accept);
                }

                if (File.Exists(paths.State))
                {
                    var state = File.ReadAllText(paths.State, Encoding.UTF8);
                    if (httpOnly)
                    {
                        state = RemoveJsonStr(state, "app_locale");
                        log("界面语言保持不变（只改 HTTP 头）");
                    }
                    else
                    {
                        state = SetJsonStr(state, "app_locale", lang, "intl");
                        log("界面语言 → " + lang);
                    }
                    File.WriteAllText(paths.State, state, new UTF8Encoding(false));
                }

                // 校验
                if (File.Exists(paths.Pref))
                {
                    var check = GetJsonStr(File.ReadAllText(paths.Pref, Encoding.UTF8), "accept_languages");
                    if (check != accept)
                    {
                        log("配置校验失败：期望 \"" + accept + "\"，实际 \"" + (check ?? "(空)") + "\"");
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                log("设置浏览器语言失败: " + ex.Message);
                return false;
            }
        }

        public static void ClearBrowserLanguage(Action<string> log)
        {
            var paths = GetBrowserPaths();
            if (paths == null) return;
            if (!StopBrowsers(log)) return;

            try
            {
                if (File.Exists(paths.Pref))
                {
                    var pref = File.ReadAllText(paths.Pref, Encoding.UTF8);
                    pref = RemoveJsonStr(pref, "accept_languages");
                    pref = RemoveJsonStr(pref, "selected_languages");
                    File.WriteAllText(paths.Pref, pref, new UTF8Encoding(false));
                }
                if (File.Exists(paths.State))
                {
                    var state = File.ReadAllText(paths.State, Encoding.UTF8);
                    state = RemoveJsonStr(state, "app_locale");
                    File.WriteAllText(paths.State, state, new UTF8Encoding(false));
                }
                log("浏览器语言已恢复跟随系统");
            }
            catch (Exception ex)
            {
                log("清除浏览器语言失败: " + ex.Message);
            }
        }

        // =================================================================
        // 系统网络（网卡 DNS / IPv6）
        // =================================================================
        static string GetDefaultAdapterName()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var props = ni.GetIPProperties();
                    if (props.GatewayAddresses.Any(g =>
                        g.Address != null &&
                        !g.Address.Equals(IPAddress.Any) &&
                        !g.Address.Equals(IPAddress.IPv6Any)))
                    {
                        return ni.Name;
                    }
                }
            }
            catch { }
            return null;
        }

        static void RunHidden(string exe, string args, int timeoutMs = 15000)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(psi))
            {
                p.WaitForExit(timeoutMs);
            }
        }

        public static void SetSystemNetwork(SwitchMode mode, Action<string> log)
        {
            if (!IsElevated())
            {
                log("改网卡 DNS / IPv6 需要管理员权限，跳过");
                return;
            }

            var name = GetDefaultAdapterName();
            if (string.IsNullOrEmpty(name))
            {
                log("找不到默认路由网卡，跳过");
                return;
            }

            try
            {
                if (mode == SwitchMode.Proxy)
                {
                    // 指向 1.1.1.1：发往它的 53 端口流量会走 TUN，被 dns-hijack 劫持
                    // 不能填 127.0.0.1 —— 回环不走 TUN，会被 ICS 接住
                    RunHidden("netsh.exe",
                        "interface ipv4 set dnsservers name=\"" + name + "\" static 1.1.1.1 primary");
                    RunHidden("netsh.exe",
                        "interface ipv4 add dnsservers name=\"" + name + "\" 8.8.8.8 index=2");
                    log(name + " DNS → 1.1.1.1, 8.8.8.8");

                    // 关闭 IPv6 绑定（需要 PowerShell，netsh 做不到）
                    RunHidden("powershell.exe",
                        "-NoProfile -ExecutionPolicy Bypass -Command \"Disable-NetAdapterBinding -Name '" + name + "' -ComponentID 'ms_tcpip6' -ErrorAction SilentlyContinue\"",
                        20000);
                    log(name + " IPv6 已关闭");
                }
                else
                {
                    RunHidden("netsh.exe",
                        "interface ipv4 set dnsservers name=\"" + name + "\" static 223.5.5.5 primary");
                    RunHidden("netsh.exe",
                        "interface ipv4 add dnsservers name=\"" + name + "\" 119.29.29.29 index=2");
                    log(name + " DNS → 223.5.5.5, 119.29.29.29");

                    RunHidden("powershell.exe",
                        "-NoProfile -ExecutionPolicy Bypass -Command \"Enable-NetAdapterBinding -Name '" + name + "' -ComponentID 'ms_tcpip6' -ErrorAction SilentlyContinue\"",
                        20000);
                    log(name + " IPv6 已恢复");
                }

                RunHidden("ipconfig.exe", "/flushdns", 10000);
                log("DNS 缓存已刷新");
            }
            catch (Exception ex)
            {
                log("设置网卡失败: " + ex.Message);
            }
        }

        // =================================================================
        // 重启 Clash
        // =================================================================
        public static void RestartClash(SwitchMode mode, Action<string> log)
        {
            if (string.IsNullOrEmpty(ClashExe))
            {
                log("找不到 Clash 程序，跳过重启");
                return;
            }

            var killFailed = new List<string>();
            foreach (var n in new[] { "MyClash", "MyClashCore", "clash-verge", "Clash for Windows" })
            {
                try
                {
                    foreach (var p in Process.GetProcessesByName(n))
                    {
                        try { p.Kill(); }
                        catch { killFailed.Add(n + "(" + p.Id + ")"); }
                        finally { p.Dispose(); }
                    }
                }
                catch { }
            }
            if (killFailed.Count > 0)
            {
                log("  [!] 有进程结束不掉（权限不足）: " + string.Join(", ", killFailed.ToArray()));
                log("      说明 Clash 是以更高权限运行的。请到 Clash 界面里手动退出并重开。");
            }
            Thread.Sleep(3000);

            try
            {
                // 用 explorer 代启：管理员权限下直接启动的子进程会随本程序退出而被杀
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + ClashExe + "\"")
                {
                    UseShellExecute = true
                });
                log("正在启动 Clash…");
            }
            catch (Exception ex)
            {
                log("启动 Clash 失败: " + ex.Message);
                return;
            }

            Thread.Sleep(14000);

            var found = false;
            foreach (var n in new[] { "MyClashCore", "clash-verge", "Clash for Windows", "mihomo" })
            {
                if (Process.GetProcessesByName(n).Length > 0) { found = true; break; }
            }
            log(found ? "Clash 已启动" : "Clash 可能没启动，请手动打开");

            if (mode == SwitchMode.Proxy)
            {
                log("等待 TUN 恢复…");
                var up = false;
                for (int i = 0; i < 10; i++)
                {
                    Thread.Sleep(2000);
                    try
                    {
                        if (NetworkInterface.GetAllNetworkInterfaces()
                            .Any(ni => ni.Name.IndexOf("Clash", StringComparison.OrdinalIgnoreCase) >= 0
                                    || ni.Name.IndexOf("Mihomo", StringComparison.OrdinalIgnoreCase) >= 0
                                    || ni.Name.IndexOf("Meta", StringComparison.OrdinalIgnoreCase) >= 0
                                    || ni.Name.IndexOf("TUN", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            up = true;
                            break;
                        }
                    }
                    catch { }
                }
                log(up ? "TUN 已恢复" : "TUN 未自动开启 —— 请到 Clash 界面手动打开「TUN 模式」");
            }
        }

        // =================================================================
        // 状态查询
        // =================================================================
        public class StatusInfo
        {
            public string ClashExe = "";
            public string ConfigDir = "";
            public string TunName = "";
            public string TunState = "";
            public string Dns = "";
            public string AutoRoute = "";
            public string Stack = "";
            public string Timezone = "";
            public string TimezoneOffset = "";
            public string BrowserLang = "";
            public string AppLocale = "";
            public string ExitSummary = "";
            public bool ExitOk;

            // 诊断用：配置说 TUN 开着，网卡却不存在，是最常见的陷阱
            public bool TunConfigEnabled;
            public bool TunAdapterExists;
            public bool ProxyEnabled;
            public string ProxyServer = "";
        }

        // 返回一条条「看起来不对」的说明。空表示一切正常。
        public static List<string> Diagnose(StatusInfo s, ExitInfo exit)
        {
            var list = new List<string>();

            if (s == null) return list;

            // 1. 配置说 TUN 开着，网卡却不存在 —— 最常见
            if (s.TunConfigEnabled && !s.TunAdapterExists)
            {
                list.Add("TUN 配置为开启，但系统里没有 TUN 网卡 —— Clash 内核没有加载新配置。");
                list.Add("解决办法：重启 Clash，或在 Clash 界面里把 TUN 关掉再打开。");
            }

            // 2. 网卡不在，系统代理也没开 → 完全直连
            if (!s.TunAdapterExists && !s.ProxyEnabled)
            {
                list.Add("TUN 关闭且系统代理未开启 —— 当前所有流量都是直连，出口 IP 显示本机真实地址。");
            }

            // 3. 出口在中国大陆
            if (exit != null && exit.Ok && string.Equals(exit.Country, "CN", StringComparison.OrdinalIgnoreCase))
            {
                list.Add("出口 IP 属于中国大陆（" + exit.City + "）—— 代理没有生效。");
            }

            return list;
        }
        public static StatusInfo GetStatus()
        {
            var s = new StatusInfo
            {
                ClashExe = ClashExe ?? "(未找到)",
                ConfigDir = ConfigDir ?? "(未找到)",
            };

            // Clash 配置
            if (!string.IsNullOrEmpty(SppPath) && File.Exists(SppPath))
            {
                try
                {
                    Dictionary<string, object> dns, tun;
                    string err;
                    if (TryReadClashSections(out dns, out tun, out err))
                    {
                        if (dns != null && dns.ContainsKey("nameserver"))
                        {
                            var ns = ToStrArray(dns["nameserver"]);
                            if (ns != null && ns.Length > 0)
                            {
                                var joined = string.Join(", ", ns);
                                var domestic = Regex.IsMatch(joined, "223\\.5\\.5\\.5|119\\.29\\.29\\.29|doh\\.pub|alidns");
                                s.Dns = (domestic ? "国内 (" : "加密 IP 型 (") + joined + ")";
                            }
                        }
                        if (tun != null)
                        {
                            object ar;
                            s.AutoRoute = tun.TryGetValue("auto-route", out ar) && ar is bool && (bool)ar ? "开启" : "关闭";
                            object st;
                            s.Stack = tun.TryGetValue("stack", out st) && st != null ? st.ToString() : "(未知)";

                            object en;
                            s.TunConfigEnabled = tun.TryGetValue("enable", out en) && en is bool && (bool)en;
                        }
                    }
                    else
                    {
                        s.Dns = "(读取失败: " + err + ")";
                    }
                }
                catch (Exception ex) { s.Dns = "(读取失败: " + Truncate(ex.Message, 40) + ")"; }
            }

            // TUN 网卡
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    var n = ni.Name;
                    if (n.IndexOf("Clash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Mihomo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Meta", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        s.TunName = n;
                        s.TunState = ni.OperationalStatus == OperationalStatus.Up ? "开启" : "关闭";
                        break;
                    }
                }
                if (string.IsNullOrEmpty(s.TunName))
                {
                    s.TunName = "";
                    s.TunState = "关闭";
                }
            }
            catch { s.TunState = "(未知)"; }

            // 网卡是否存在（配置说开着不代表真开着）
            s.TunAdapterExists = !string.IsNullOrEmpty(s.TunName);

            // 系统代理（IE/WinINET）
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key != null)
                    {
                        var pe = key.GetValue("ProxyEnable");
                        s.ProxyEnabled = pe != null && Convert.ToInt32(pe) != 0;
                        s.ProxyServer = (key.GetValue("ProxyServer") as string) ?? "";
                    }
                }
            }
            catch { }

            // 系统时区
            try
            {
                var tz = TimeZoneInfo.Local;
                s.Timezone = tz.Id;
                var off = tz.BaseUtcOffset;
                s.TimezoneOffset = (off >= TimeSpan.Zero ? "+" : "-") +
                    Math.Abs(off.Hours).ToString("00") + ":" + Math.Abs(off.Minutes).ToString("00");
            }
            catch { }

            // 浏览器语言
            var paths = GetBrowserPaths();
            if (paths != null)
            {
                try
                {
                    if (File.Exists(paths.Pref))
                        s.BrowserLang = GetJsonStr(File.ReadAllText(paths.Pref, Encoding.UTF8), "accept_languages") ?? "(跟随系统)";
                    if (File.Exists(paths.State))
                        s.AppLocale = GetJsonStr(File.ReadAllText(paths.State, Encoding.UTF8), "app_locale") ?? "(跟随系统)";
                }
                catch { }
            }

            return s;
        }

        // =================================================================
        // 主流程
        // =================================================================
        public static void RunSwitch(SwitchMode mode, SwitchOptions opts, Action<string> log)
        {
            log("");
            log("========== 切换到 " + (mode == SwitchMode.Proxy ? "全局 TUN 模式" : "本地直连模式") + " ==========");
            log("");

            // ---- 1. 探测出口 ----
            log("[1/5] 探测代理出口");
            ExitInfo exitInfo = null;
            var needExit = mode == SwitchMode.Proxy && (!opts.SkipTimezone || !opts.SkipLanguage);
            if (needExit)
            {
                var clashAlive = Process.GetProcessesByName("MyClashCore").Length > 0
                              || Process.GetProcessesByName("clash-verge").Length > 0
                              || Process.GetProcessesByName("Clash for Windows").Length > 0
                              || Process.GetProcessesByName("mihomo").Length > 0;
                if (!clashAlive)
                {
                    log("  [!!] Clash 没在运行，取不到出口信息");
                    log("       先启动 Clash（并打开 TUN）再试，或勾选「不改时区」「不改语言」跳过");
                }
                else
                {
                    exitInfo = GetExitInfo(null, opts.ManualCountry);
                    if (exitInfo.Ok)
                    {
                        log("  出口: " + MaskIp(exitInfo.Ip) + "  " + exitInfo.Country + " " + exitInfo.City +
                            "  " + (string.IsNullOrEmpty(exitInfo.Timezone) ? "(时区未知)" : exitInfo.Timezone) +
                            "  [" + exitInfo.Source + "]");
                    }
                    else
                    {
                        log("  [!!] 探测失败: " + exitInfo.Reason);
                        if (!string.IsNullOrEmpty(exitInfo.Ip)) log("       已知 IP: " + MaskIp(exitInfo.Ip));
                        if (!string.IsNullOrEmpty(exitInfo.Detail)) log("       详情: " + exitInfo.Detail);
                        if (!string.IsNullOrEmpty(exitInfo.Hint)) log("       建议: " + exitInfo.Hint);
                        log("       本次将跳过时区和语言，只改 DNS/TUN");
                    }
                }
            }
            else
            {
                log("  跳过（本地模式，或已勾选跳过）");
            }

            // ---- 2. 写 Clash 配置 ----
            log("");
            log("[2/5] 写 Clash 配置（DNS + TUN）");
            WriteClashConfig(mode, log);

            // ---- 3. 系统网络 + 时区 ----
            log("");
            log("[3/5] 系统设置");
            SetSystemNetwork(mode, log);

            if (opts.SkipTimezone)
            {
                log("  时区: 已跳过");
            }
            else if (mode == SwitchMode.Proxy)
            {
                if (exitInfo != null && exitInfo.Ok)
                    SetSystemTimezone(exitInfo.Timezone, log);
                else
                    log("  时区: 没有出口信息，保持当前时区");
            }
            else
            {
                SetSystemTimezone("Asia/Shanghai", log);
            }

            // ---- 4. 浏览器语言 ----
            log("");
            log("[4/5] 浏览器语言");
            if (opts.SkipLanguage)
            {
                log("  已跳过");
            }
            else if (mode == SwitchMode.Proxy)
            {
                string langCode = null;
                if (!string.IsNullOrEmpty(exitInfo != null ? exitInfo.Country : null))
                {
                    string mapped;
                    if (CountryLang.TryGetValue(exitInfo.Country, out mapped)) langCode = mapped;
                }
                if (!string.IsNullOrEmpty(langCode))
                {
                    log("  目标语言: " + langCode);
                    if (SetBrowserLanguage(langCode, opts.LangHttpOnly, log))
                        log("  [OK] 浏览器语言 → " + langCode);
                    else
                        log("  [!!] 浏览器语言设置失败");
                }
                else
                {
                    log("  没有出口国家的语言映射，跳过");
                }
            }
            else
            {
                ClearBrowserLanguage(log);
                log("  [OK] 浏览器语言已恢复跟随系统");
            }

            // ---- 5. 重启 ----
            log("");
            log("[5/5] 重启 Clash");
            if (opts.SkipRestart)
            {
                log("  已跳过，手动启动后生效");
            }
            else
            {
                RestartClash(mode, log);
            }

            log("");
            log("========== 完成 ==========");
        }
    }

    // =====================================================================
    // 主窗体
    // =====================================================================

    public class MainForm : Form
    {
        private Label lblClashExe, lblConfigDir, lblTun, lblDns, lblStack, lblTz, lblLang, lblExit;
        private Button btnToggleExit;
        private ExitInfo _lastExit;        // 最近一次探测结果（切换显示时不用重查）
        private string _lastExitError;     // 查询异常时的文本
        private string _lastDiagKey = "";  // 上次诊断结果（变化才写日志，避免刷屏）
        private Button btnProxy, btnLocal, btnRefresh, btnOpenConfig, btnTestDns, btnElevate, btnClearLog, btnDiagnose;
        private CheckBox chkSkipTz, chkSkipLang, chkHttpOnly, chkSkipRestart;
        private TextBox txtManualCountry;
        private RichTextBox rtbLog;
        private StatusStrip statusStrip;
        private ToolStripStatusLabel statusLabel;
        private GroupBox grpStatus, grpActions, grpLog;

        public MainForm()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
            catch { }

            // 必须在 BuildUI 之前读设置 —— 否则按钮文字会按默认值渲染
            Core.LoadSettings();

            Text = "Clash 一键切换";
            Size = new Size(920, 740);
            MinimumSize = new Size(820, 660);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.FromArgb(32, 32, 36);
            ForeColor = Color.FromArgb(230, 230, 235);

            BuildUI();

            Load += (s, e) =>
            {
                AppendLog("正在探测 Clash 路径…", Color.Gray);
                Core.Initialize(msg => AppendLog(msg, Color.Gray));
                RefreshStatus();
                AppendLog("就绪。选择上方模式开始。", Color.LightGreen);
            };
        }

        private void BuildUI()
        {
            // ---------- 状态区 ----------
            grpStatus = new GroupBox
            {
                Text = " 当前状态 ",
                Location = new Point(12, 10),
                Size = new Size(880, 222),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Color.FromArgb(200, 200, 210),
            };

            int y = 24;
            int valueX = 130;
            int rowH = 24;

            grpStatus.Controls.Add(MakeCaption("Clash 程序", 12, y));
            lblClashExe = MakeValue(valueX, y, 720);
            grpStatus.Controls.Add(lblClashExe);
            y += rowH;

            grpStatus.Controls.Add(MakeCaption("配置目录", 12, y));
            lblConfigDir = MakeValue(valueX, y, 720);
            grpStatus.Controls.Add(lblConfigDir);
            y += rowH;

            grpStatus.Controls.Add(MakeCaption("TUN", 12, y));
            lblTun = MakeValue(valueX, y, 720);
            grpStatus.Controls.Add(lblTun);
            y += rowH;

            grpStatus.Controls.Add(MakeCaption("DNS", 12, y));
            lblDns = MakeValue(valueX, y, 720);
            grpStatus.Controls.Add(lblDns);
            y += rowH;

            grpStatus.Controls.Add(MakeCaption("TUN 栈", 12, y));
            lblStack = MakeValue(valueX, y, 720);
            grpStatus.Controls.Add(lblStack);
            y += rowH;

            grpStatus.Controls.Add(MakeCaption("系统时区", 12, y));
            lblTz = MakeValue(valueX, y, 720);
            grpStatus.Controls.Add(lblTz);
            y += rowH;

            grpStatus.Controls.Add(MakeCaption("浏览器语言", 12, y));
            lblLang = MakeValue(valueX, y, 720);
            grpStatus.Controls.Add(lblLang);
            y += rowH;

            grpStatus.Controls.Add(MakeCaption("出口 IP", 12, y));
            lblExit = MakeValue(valueX, y, 600);
            lblExit.ForeColor = Color.FromArgb(120, 220, 160);
            grpStatus.Controls.Add(lblExit);

            // 小按钮：切换出口 IP 的显示 / 隐藏（怕旁人看到）
            btnToggleExit = new Button
            {
                Text = Core.HideExitIp ? "显示" : "隐藏",
                Location = new Point(742, y - 2),
                Size = new Size(88, 23),
                BackColor = Color.FromArgb(52, 52, 58),
                ForeColor = Color.FromArgb(200, 200, 210),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8f),
                Cursor = Cursors.Hand,
            };
            btnToggleExit.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 95);
            btnToggleExit.Click += (s, e) =>
            {
                Core.HideExitIp = !Core.HideExitIp;
                Core.SaveSettings();
                btnToggleExit.Text = Core.HideExitIp ? "显示" : "隐藏";
                RenderExit();
                AppendLog(Core.HideExitIp ? "出口 IP 已隐藏" : "出口 IP 已显示",
                    Core.HideExitIp ? Color.FromArgb(230, 200, 120) : Color.FromArgb(150, 150, 165));
            };
            grpStatus.Controls.Add(btnToggleExit);

            Controls.Add(grpStatus);

            // ---------- 操作区 ----------
            grpActions = new GroupBox
            {
                Text = " 操作 ",
                Location = new Point(12, 238),
                Size = new Size(880, 176),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Color.FromArgb(200, 200, 210),
            };

            btnProxy = MakeBigButton("全局 TUN 模式", 16, 26, 250, 56, Color.FromArgb(46, 125, 78));
            btnProxy.Click += async (s, e) => await RunSwitchAsync(SwitchMode.Proxy);
            grpActions.Controls.Add(btnProxy);

            var lblProxyHint = new Label
            {
                Text = "零国内 DNS + TUN/gvisor + 时区/语言对齐",
                Location = new Point(18, 86),
                Size = new Size(250, 20),
                ForeColor = Color.FromArgb(150, 150, 160),
                Font = new Font("Microsoft YaHei UI", 8f),
            };
            grpActions.Controls.Add(lblProxyHint);

            btnLocal = MakeBigButton("本地直连模式", 282, 26, 250, 56, Color.FromArgb(70, 90, 140));
            btnLocal.Click += async (s, e) => await RunSwitchAsync(SwitchMode.Local);
            grpActions.Controls.Add(btnLocal);

            var lblLocalHint = new Label
            {
                Text = "国内 DNS + 北京时区 + 浏览器中文",
                Location = new Point(284, 86),
                Size = new Size(250, 20),
                ForeColor = Color.FromArgb(150, 150, 160),
                Font = new Font("Microsoft YaHei UI", 8f),
            };
            grpActions.Controls.Add(lblLocalHint);

            btnRefresh = new Button
            {
                Text = "刷新状态",
                Location = new Point(548, 26),
                Size = new Size(150, 56),
                BackColor = Color.FromArgb(60, 60, 68),
                ForeColor = Color.FromArgb(230, 230, 235),
                FlatStyle = FlatStyle.Flat,
            };
            btnRefresh.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 100);
            btnRefresh.Click += (s, e) => RefreshStatus();
            grpActions.Controls.Add(btnRefresh);

            btnOpenConfig = new Button
            {
                Text = "打开配置目录",
                Location = new Point(708, 26),
                Size = new Size(150, 56),
                BackColor = Color.FromArgb(60, 60, 68),
                ForeColor = Color.FromArgb(230, 230, 235),
                FlatStyle = FlatStyle.Flat,
            };
            btnOpenConfig.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 100);
            btnOpenConfig.Click += (s, e) => OpenConfigDir();
            grpActions.Controls.Add(btnOpenConfig);

            // 选项行（宽度必须互不重叠：16/160/330/635 各就各位）
            int optY = 118;
            chkSkipTz = MakeCheckBox("不改系统时区", 16, optY, 140);
            grpActions.Controls.Add(chkSkipTz);

            chkSkipLang = MakeCheckBox("不改浏览器语言", 162, optY, 160);
            grpActions.Controls.Add(chkSkipLang);

            chkHttpOnly = MakeCheckBox("界面保持中文（只改 HTTP 头）", 330, optY, 290);
            grpActions.Controls.Add(chkHttpOnly);

            chkSkipRestart = MakeCheckBox("不重启 Clash", 636, optY, 150);
            grpActions.Controls.Add(chkSkipRestart);

            var lblManual = new Label
            {
                Text = "手动指定国家:",
                Location = new Point(16, 146),
                Size = new Size(96, 22),
                ForeColor = Color.FromArgb(170, 170, 180),
            };
            grpActions.Controls.Add(lblManual);

            txtManualCountry = new TextBox
            {
                Location = new Point(116, 144),
                Size = new Size(80, 24),
                BackColor = Color.FromArgb(48, 48, 54),
                ForeColor = Color.FromArgb(230, 230, 235),
                BorderStyle = BorderStyle.FixedSingle,
                MaxLength = 2,
                CharacterCasing = CharacterCasing.Upper,
            };
            grpActions.Controls.Add(txtManualCountry);

            var lblManualHint = new Label
            {
                Text = "（两位代码，如 JP / KR / US / DE，留空自动探测）",
                Location = new Point(202, 147),
                Size = new Size(360, 20),
                ForeColor = Color.FromArgb(130, 130, 140),
                Font = new Font("Microsoft YaHei UI", 8f),
            };
            grpActions.Controls.Add(lblManualHint);

            Controls.Add(grpActions);

            // ---------- 日志区 ----------
            grpLog = new GroupBox
            {
                Text = " 日志 ",
                Location = new Point(12, 414),
                Size = new Size(880, 240),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Color.FromArgb(200, 200, 210),
            };

            rtbLog = new RichTextBox
            {
                Location = new Point(12, 22),
                Size = new Size(856, 186),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(22, 22, 26),
                ForeColor = Color.FromArgb(210, 210, 220),
                Font = new Font("Consolas", 9f),
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                DetectUrls = false,
            };
            grpLog.Controls.Add(rtbLog);

            btnDiagnose = new Button
            {
                Text = "诊断",
                Location = new Point(336, 210),
                Size = new Size(100, 24),
                BackColor = Color.FromArgb(55, 55, 62),
                ForeColor = Color.FromArgb(210, 210, 220),
                FlatStyle = FlatStyle.Flat,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            };
            btnDiagnose.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 95);
            btnDiagnose.Click += (s, e) => RunDiagnosis(true);
            grpLog.Controls.Add(btnDiagnose);

            btnClearLog = new Button
            {
                Text = "清空日志",
                Location = new Point(712, 210),
                Size = new Size(100, 24),
                BackColor = Color.FromArgb(55, 55, 62),
                ForeColor = Color.FromArgb(210, 210, 220),
                FlatStyle = FlatStyle.Flat,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            };
            btnClearLog.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 95);
            btnClearLog.Click += (s, e) => rtbLog.Clear();
            grpLog.Controls.Add(btnClearLog);

            btnTestDns = new Button
            {
                Text = "打开 DNS 检测页",
                Location = new Point(596, 210),
                Size = new Size(110, 24),
                BackColor = Color.FromArgb(55, 55, 62),
                ForeColor = Color.FromArgb(210, 210, 220),
                FlatStyle = FlatStyle.Flat,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            };
            btnTestDns.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 95);
            btnTestDns.Click += (s, e) => OpenDnsTest();
            grpLog.Controls.Add(btnTestDns);

            btnElevate = new Button
            {
                Text = "以管理员身份重启",
                Location = new Point(456, 210),
                Size = new Size(132, 24),
                BackColor = Color.FromArgb(120, 80, 40),
                ForeColor = Color.FromArgb(240, 230, 210),
                FlatStyle = FlatStyle.Flat,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            };
            btnElevate.FlatAppearance.BorderColor = Color.FromArgb(150, 110, 60);
            btnElevate.Click += (s, e) => RelaunchElevated();
            grpLog.Controls.Add(btnElevate);

            Controls.Add(grpLog);

            // ---------- 状态栏 ----------
            statusStrip = new StatusStrip
            {
                BackColor = Color.FromArgb(26, 26, 30),
                ForeColor = Color.FromArgb(180, 180, 190),
                SizingGrip = true,
            };
            statusLabel = new ToolStripStatusLabel("就绪");
            statusStrip.Items.Add(statusLabel);
            Controls.Add(statusStrip);
        }

        private Label MakeCaption(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(110, 22),
                ForeColor = Color.FromArgb(150, 150, 165),
            };
        }

        private Label MakeValue(int x, int y, int w)
        {
            return new Label
            {
                Text = "…",
                Location = new Point(x, y),
                Size = new Size(w, 22),
                AutoEllipsis = true,
                ForeColor = Color.FromArgb(225, 225, 235),
            };
        }

        private Button MakeBigButton(string text, int x, int y, int w, int h, Color back)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = back,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 100);
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        private CheckBox MakeCheckBox(string text, int x, int y, int w)
        {
            return new CheckBox
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 24),
                ForeColor = Color.FromArgb(210, 210, 220),
                FlatStyle = FlatStyle.Flat,
            };
        }

        private void AppendLog(string msg, Color color)
        {
            if (rtbLog.InvokeRequired)
            {
                rtbLog.BeginInvoke(new Action(() => AppendLog(msg, color)));
                return;
            }
            rtbLog.SelectionStart = rtbLog.TextLength;
            rtbLog.SelectionLength = 0;
            rtbLog.SelectionColor = color;
            rtbLog.AppendText(msg + Environment.NewLine);
            rtbLog.SelectionStart = rtbLog.TextLength;
            rtbLog.ScrollToCaret();
        }

        private void SetBusy(bool busy, string text = null)
        {
            btnProxy.Enabled = !busy;
            btnLocal.Enabled = !busy;
            btnRefresh.Enabled = !busy;
            btnElevate.Enabled = !busy;
            if (text != null)
            {
                statusLabel.Text = text;
            }
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        // 一致性检查：配置说的和实际不符时，明确说出来
        private void RunDiagnosis(bool force = false)
        {
            try
            {
                var s = Core.GetStatus();
                var diag = Core.Diagnose(s, _lastExit);
                var key = string.Join("|", diag.ToArray());
                if (!force && key == _lastDiagKey) return;
                _lastDiagKey = key;

                if (diag.Count == 0)
                {
                    if (force) AppendLog("  [OK] 未发现问题", Color.FromArgb(120, 220, 160));
                    return;
                }

                AppendLog("", Color.Gray);
                foreach (var d in diag)
                    AppendLog("  [!] " + d, Color.FromArgb(235, 150, 120));
                AppendLog("", Color.Gray);
            }
            catch (Exception ex)
            {
                AppendLog("诊断失败: " + ex.Message, Color.OrangeRed);
            }
        }
        // 统一渲染出口 IP 那一行：隐藏时打码，但保留国家/城市/时区，
        // 这样截图时既有隐私，又能看出工具确实识别对了地区。
        private void RenderExit()
        {
            if (_lastExitError != null)
            {
                lblExit.Text = _lastExitError;
                lblExit.ForeColor = Color.FromArgb(230, 160, 120);
                return;
            }

            var r = _lastExit;
            if (r == null)
            {
                lblExit.Text = "查询中…";
                lblExit.ForeColor = Color.Gray;
                return;
            }

            if (r.Ok)
            {
                var isCn = string.Equals(r.Country, "CN", StringComparison.OrdinalIgnoreCase);
                lblExit.Text = Core.MaskIp(r.Ip) + "  " + r.Country + " " + r.City +
                    "  " + (string.IsNullOrEmpty(r.Timezone) ? "" : r.Timezone) +
                    "  [" + r.Source + "]" +
                    (isCn ? "   ⚠ 中国大陆，未走代理" : "");
                lblExit.ForeColor = isCn
                    ? Color.FromArgb(235, 120, 110)
                    : Color.FromArgb(120, 220, 160);
            }
            else
            {
                lblExit.Text = r.Reason +
                    (string.IsNullOrEmpty(r.Ip) ? "" : "  (" + Core.MaskIp(r.Ip) + ")");
                lblExit.ForeColor = Color.FromArgb(230, 160, 120);
            }
        }

        private void RefreshStatus()
        {
            try
            {
                var s = Core.GetStatus();

                lblClashExe.Text = s.ClashExe;
                lblConfigDir.Text = s.ConfigDir;

                if (s.TunConfigEnabled && !s.TunAdapterExists)
                {
                    // 最容易误判的情况：配置写着开启，网卡根本没建出来
                    lblTun.Text = "配置已开启，但网卡未创建 —— 需要重启 Clash";
                    lblTun.ForeColor = Color.FromArgb(235, 120, 110);
                }
                else if (s.TunAdapterExists)
                {
                    lblTun.Text = "开启 (" + s.TunName + ")";
                    lblTun.ForeColor = Color.FromArgb(120, 220, 160);
                }
                else
                {
                    lblTun.Text = "关闭" + (s.ProxyEnabled
                        ? "（系统代理 " + s.ProxyServer + " 已开启）"
                        : "（系统代理也未开启 → 全部直连）");
                    lblTun.ForeColor = s.ProxyEnabled
                        ? Color.FromArgb(230, 200, 120)
                        : Color.FromArgb(235, 120, 110);
                }

                lblDns.Text = string.IsNullOrEmpty(s.Dns) ? "(未知)" : s.Dns;
                lblDns.ForeColor = s.Dns.StartsWith("加密")
                    ? Color.FromArgb(120, 220, 160)
                    : Color.FromArgb(230, 200, 120);

                lblStack.Text = string.IsNullOrEmpty(s.Stack) ? "(未知)" : s.Stack;
                lblTz.Text = s.Timezone + "  " + s.TimezoneOffset;
                lblLang.Text = (string.IsNullOrEmpty(s.BrowserLang) ? "(跟随系统)" : s.BrowserLang)
                             + "   app_locale=" + (string.IsNullOrEmpty(s.AppLocale) ? "(跟随系统)" : s.AppLocale);

                statusLabel.Text = Core.IsElevated() ? "管理员权限: 有" : "管理员权限: 无（时区/网卡设置会跳过）";
                statusLabel.ForeColor = Core.IsElevated()
                    ? Color.FromArgb(120, 220, 160)
                    : Color.FromArgb(230, 200, 120);

                btnElevate.Visible = !Core.IsElevated();

                // 出口 IP 异步查，不阻塞 UI
                _lastExit = null;
                _lastExitError = null;
                RenderExit();

                var manual = txtManualCountry.Text.Trim();
                Task.Run(() =>
                {
                    try
                    {
                        var r = Core.GetExitInfo(null, string.IsNullOrEmpty(manual) ? null : manual);
                        BeginInvoke(new Action(() =>
                        {
                            _lastExit = r;
                            RenderExit();
                            RunDiagnosis();
                        }));
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            _lastExitError = "查询失败: " + ex.Message;
                            RenderExit();
                        }));
                    }
                });
            }
            catch (Exception ex)
            {
                AppendLog("刷新状态失败: " + ex.Message, Color.OrangeRed);
            }
        }

        private async Task RunSwitchAsync(SwitchMode mode)
        {
            var opts = new SwitchOptions
            {
                SkipTimezone = chkSkipTz.Checked,
                SkipLanguage = chkSkipLang.Checked,
                LangHttpOnly = chkHttpOnly.Checked,
                SkipRestart = chkSkipRestart.Checked,
                ManualCountry = string.IsNullOrWhiteSpace(txtManualCountry.Text)
                    ? null
                    : txtManualCountry.Text.Trim().ToUpper(),
            };

            if (mode == SwitchMode.Proxy && (!opts.SkipTimezone || !opts.SkipLanguage) && !Core.IsElevated())
            {
                var r = MessageBox.Show(
                    "改系统时区和网卡设置需要管理员权限。\n\n" +
                    "当前不是管理员，这些步骤会被跳过（DNS 和浏览器语言仍会生效）。\n\n" +
                    "要以管理员身份重启本程序吗？",
                    "需要管理员权限",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.Yes)
                {
                    RelaunchElevated();
                    return;
                }
            }

            SetBusy(true, "执行中…");
            AppendLog("", Color.Gray);

            try
            {
                await Task.Run(() => Core.RunSwitch(mode, opts, msg => AppendLog(msg, Color.FromArgb(210, 210, 220))));
            }
            catch (Exception ex)
            {
                AppendLog("执行失败: " + ex.Message, Color.OrangeRed);
            }
            finally
            {
                SetBusy(false, "完成");
                RefreshStatus();
            }
        }

        private void OpenConfigDir()
        {
            var dir = Core.ConfigDir;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                MessageBox.Show("找不到配置目录。\n\n已探测: " + (dir ?? "(null)"), "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try { Process.Start("explorer.exe", "\"" + dir + "\""); }
            catch (Exception ex) { AppendLog("打开目录失败: " + ex.Message, Color.OrangeRed); }
        }

        private void OpenDnsTest()
        {
            try { Process.Start("https://ip.net.coffee/dns/"); }
            catch (Exception ex) { AppendLog("打开网页失败: " + ex.Message, Color.OrangeRed); }
        }

        private void RelaunchElevated()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    UseShellExecute = true,
                    Verb = "runas",
                };
                Process.Start(psi);
                Application.Exit();
            }
            catch (Exception ex)
            {
                AppendLog("提权失败: " + ex.Message, Color.OrangeRed);
                MessageBox.Show("提权失败（可能点了「否」）：\n" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    static class Program
    {
        // winexe 没有自带控制台；命令行模式下要挂到父进程的控制台上才能看到输出
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool AttachConsole(int dwProcessId);
        const int ATTACH_PARENT_PROCESS = -1;

        [STAThread]
        static void Main(string[] args)
        {
            // ---- 命令行模式（自检 / 排错，不弹窗）----
            if (args != null && args.Length > 0)
            {
                AttachConsole(ATTACH_PARENT_PROCESS);

                var a = args[0].ToLowerInvariant();
                if (a == "--version" || a == "-v")
                {
                    Console.WriteLine("ClashSwitch 1.1.2");
                    return;
                }
                if (a == "--selftest")
                {
                    Environment.ExitCode = SelfTest();
                    return;
                }
                if (a == "--help" || a == "-h" || a == "-?" || a == "/?")
                {
                    Console.OutputEncoding = Encoding.UTF8;
                    Console.WriteLine("Clash 一键切换 v1.1.2");
                    Console.WriteLine();
                    Console.WriteLine("  ClashSwitch.exe              启动图形界面");
                    Console.WriteLine("  ClashSwitch.exe --selftest   自检（只读，不改任何配置）");
                    Console.WriteLine("  ClashSwitch.exe --version    显示版本");
                    return;
                }
            }

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show("程序启动失败：\n\n" + ex.ToString(), "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // 只在内存里做「读出 → 写回 → 再读」往返，不落盘。
        // 用来证明 JSON 序列化不会丢字段（这是最危险的一步）。
        //
        // 注意：本程序是 winexe，没有自带控制台。AttachConsole 在输出被重定向时
        // 也拿不到句柄，所以结果同时写一份到 exe 旁边的 selftest.txt。
        static int SelfTest()
        {
            var sw = new StringWriter();
            var realOut = Console.Out;
            Console.SetOut(sw);

            int code;
            try
            {
                code = SelfTestCore();
            }
            catch (Exception ex)
            {
                Console.WriteLine("[XX] 自检异常: " + ex);
                code = 3;
            }
            finally
            {
                Console.SetOut(realOut);
            }

            var text = sw.ToString();

            try
            {
                Console.OutputEncoding = Encoding.UTF8;
                Console.Write(text);
                Console.Out.Flush();
            }
            catch { }

            try
            {
                var dir = Path.GetDirectoryName(Application.ExecutablePath);
                File.WriteAllText(Path.Combine(dir, "selftest.txt"), text, new UTF8Encoding(false));
            }
            catch
            {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "ClashSwitch-selftest.txt"), text, new UTF8Encoding(false)); }
                catch { }
            }

            return code;
        }

        static int SelfTestCore()
        {
            var fails = 0;


            Console.WriteLine("=== ClashSwitch 自检 ===");
            Console.WriteLine();

            Core.Initialize(msg => Console.WriteLine("  " + msg));
            Console.WriteLine("  管理员权限: " + (Core.IsElevated() ? "有" : "无"));
            Console.WriteLine();

            // 1. 读配置
            Console.WriteLine("[1] 读 Clash 配置");
            if (string.IsNullOrEmpty(Core.SppPath) || !File.Exists(Core.SppPath))
            {
                Console.WriteLine("  [XX] 找不到 shared_preferences.json");
                return 1;
            }
            var size = new FileInfo(Core.SppPath).Length;
            Console.WriteLine("  " + Core.SppPath);
            Console.WriteLine("  " + Math.Round(size / 1024.0, 1) + " KB");

            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var raw = File.ReadAllText(Core.SppPath, Encoding.UTF8);
            var outer = ser.Deserialize<Dictionary<string, object>>(raw);
            if (outer == null) { Console.WriteLine("  [XX] 外层 JSON 解析失败"); return 1; }
            var innerStr = outer["flutter.config"] as string;
            var inner = ser.Deserialize<Dictionary<string, object>>(innerStr);
            if (inner == null) { Console.WriteLine("  [XX] flutter.config 解析失败"); return 1; }
            Console.WriteLine("  [OK] 外层 " + outer.Count + " 键 / 内层 " + inner.Count + " 键");

            var cc = inner["patchClashConfig"] as Dictionary<string, object>;
            if (cc == null) { Console.WriteLine("  [XX] 没有 patchClashConfig"); return 1; }
            Console.WriteLine("  [OK] patchClashConfig " + cc.Count + " 键");

            var dns1 = cc.ContainsKey("dns") ? cc["dns"] as Dictionary<string, object> : null;
            var tun1 = cc.ContainsKey("tun") ? cc["tun"] as Dictionary<string, object> : null;
            var ns1 = Core.ToStrArray(dns1 != null && dns1.ContainsKey("nameserver") ? dns1["nameserver"] : null);
            var stack1 = tun1 != null && tun1.ContainsKey("stack") ? Convert.ToString(tun1["stack"]) : null;
            Console.WriteLine("  nameserver: " + (ns1 == null ? "(无)" : string.Join(", ", ns1)));
            Console.WriteLine("  stack:      " + (stack1 ?? "(无)"));

            // 2. 往返测试
            Console.WriteLine();
            Console.WriteLine("[2] JSON 往返测试（只改内存，不落盘）");
            var rt = ser.Deserialize<Dictionary<string, object>>(ser.Serialize(inner));
            var cc2 = rt["patchClashConfig"] as Dictionary<string, object>;
            var dns2 = cc2 != null && cc2.ContainsKey("dns") ? cc2["dns"] as Dictionary<string, object> : null;
            var tun2 = cc2 != null && cc2.ContainsKey("tun") ? cc2["tun"] as Dictionary<string, object> : null;

            var ns2 = Core.ToStrArray(dns2 != null && dns2.ContainsKey("nameserver") ? dns2["nameserver"] : null);
            var stack2 = tun2 != null && tun2.ContainsKey("stack") ? Convert.ToString(tun2["stack"]) : null;

            if (ns1 != null && ns2 != null && string.Join("|", ns1) == string.Join("|", ns2))
                Console.WriteLine("  [OK] nameserver 完整保留");
            else { Console.WriteLine("  [XX] nameserver 丢失或不一致"); fails++; }

            if (stack1 == stack2)
                Console.WriteLine("  [OK] stack 一致");
            else { Console.WriteLine("  [XX] stack 不一致: " + stack1 + " → " + stack2); fails++; }

            // 顶层键数量
            if (outer.Count == ser.Deserialize<Dictionary<string, object>>(ser.Serialize(outer)).Count)
                Console.WriteLine("  [OK] 外层键数量不变");
            else { Console.WriteLine("  [XX] 外层键数量变化"); fails++; }

            // 3. 出口探测
            Console.WriteLine();
            Console.WriteLine("[3] 出口探测");
            var sw = Stopwatch.StartNew();
            var ex = Core.GetExitInfo();
            sw.Stop();
            Console.WriteLine("  耗时 " + sw.ElapsedMilliseconds + " ms（取 IP " + ex.IpMs + " ms + 查位置 " + ex.GeoMs + " ms）" +
                "  （代理设置: " + (Core.GetExplicitProxy() == null ? "直连" : "使用系统代理") + "）");
            if (ex.Ok)
                Console.WriteLine("  [OK] " + Core.MaskIp(ex.Ip) + "  " + ex.Country + " " + ex.City + "  " + ex.Timezone + "  [" + ex.Source + "]");
            else
            {
                Console.WriteLine("  [!!] " + ex.Reason);
                if (!string.IsNullOrEmpty(ex.Detail)) Console.WriteLine("       详情: " + ex.Detail);
                fails++;
            }

            // 4. 时区映射
            Console.WriteLine();
            Console.WriteLine("[4] 时区映射");
            if (ex.Ok && !string.IsNullOrEmpty(ex.Timezone))
            {
                string win;
                if (Core.TzMap.TryGetValue(ex.Timezone, out win))
                {
                    var exists = TimeZoneInfo.GetSystemTimeZones().Any(z => z.Id == win);
                    Console.WriteLine((exists ? "  [OK] " : "  [XX] ") + ex.Timezone + " → " + win + (exists ? "" : "（Windows 无此 ID）"));
                    if (!exists) fails++;
                }
                else { Console.WriteLine("  [!!] " + ex.Timezone + " 不在映射表"); fails++; }
            }
            else Console.WriteLine("  (跳过)");

            // 5. 语言映射
            Console.WriteLine();
            Console.WriteLine("[5] 语言映射");
            if (ex.Ok && !string.IsNullOrEmpty(ex.Country))
            {
                string lang;
                if (Core.CountryLang.TryGetValue(ex.Country, out lang))
                    Console.WriteLine("  [OK] " + ex.Country + " → " + lang);
                else { Console.WriteLine("  [!!] " + ex.Country + " 不在映射表"); fails++; }
            }
            else Console.WriteLine("  (跳过)");

            // 6. 浏览器
            Console.WriteLine();
            Console.WriteLine("[6] 浏览器语言");
            var st = Core.GetStatus();
            Console.WriteLine("  accept_languages: " + (string.IsNullOrEmpty(st.BrowserLang) ? "(跟随系统)" : st.BrowserLang));
            Console.WriteLine("  app_locale:       " + (string.IsNullOrEmpty(st.AppLocale) ? "(跟随系统)" : st.AppLocale));

            // 7. 一致性检查：配置说的和实际符不符
            Console.WriteLine();
            Console.WriteLine("[7] 一致性检查");
            var st2 = Core.GetStatus();
            Console.WriteLine("  TUN 配置:     " + (st2.TunConfigEnabled ? "开启" : "关闭"));
            Console.WriteLine("  TUN 网卡:     " + (st2.TunAdapterExists ? st2.TunName : "(不存在)"));
            Console.WriteLine("  系统代理:     " + (st2.ProxyEnabled ? st2.ProxyServer : "未开启"));

            var diag = Core.Diagnose(st2, ex);
            if (diag.Count == 0)
            {
                Console.WriteLine("  [OK] 未发现问题");
            }
            else
            {
                foreach (var d in diag)
                    Console.WriteLine("  [!]  " + d);
                fails++;
            }

            Console.WriteLine();
            Console.WriteLine("=== 自检完成，失败项: " + fails + " ===");
            return fails == 0 ? 0 : 2;
        }
    }
}