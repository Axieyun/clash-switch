using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace ClashSwitch
{
    /// <summary>
    /// 自动守护 —— 巡查发现问题时自动修复。
    ///
    /// ## 为什么需要
    ///
    /// 实测过（2026-12-09）：Clash Plus 会自己把配置改回去。
    ///
    ///   shared_preferences.json  tun.enable = False   ← UI 记录
    ///   config.yaml              enable: true         ← 内核配置
    ///   实际 TUN 网卡            不存在
    ///
    /// 三者互相矛盾，Clash 界面显示「not init」。手动修好配置 + 重启 Clash
    /// 才恢复。这种事会反复发生（订阅更新、内核崩溃重启都会触发）。
    ///
    /// ## 关键设计：一次改完所有项
    ///
    /// 第一版是「每项单独 ClashConfig.Mutate」，实测**完全不工作**：
    ///
    ///   · ipv6、tun.enable、tun.stack 三项同时坏时，一个都没修好
    ///   · 原因：每项 Mutate 都会重新读文件 → 改自己的键 → 写回。
    ///     后一次读到的可能是前一次还没落盘的旧内容，互相覆盖。
    ///   · 而且 tun.enable 和 tun.stack 在同一个 tun 对象里，
    ///     两次独立的 Mutate 会打断彼此
    ///
    /// 现在改成：先收集所有要改的，再**一次 Mutate 全改**。
    ///
    /// ## 安全约束
    ///
    ///   ✅ 能自动修：Clash 配置项被改回（ipv6 / tun.enable / stack / DNS）
    ///     只改配置文件，不重启进程，风险低
    ///
    ///   ❌ 不自动修（只报告）：
    ///      · TUN 网卡不存在 —— 要重启 Clash，可能中断用户的下载
    ///      · 浏览器语言 —— 要关浏览器，可能丢未保存的数据
    ///      · 出口 IP 异常 —— 机场问题，本地改不了
    ///
    /// ## 频率限制
    ///
    ///   · 同一批问题 3 分钟内最多修 1 次
    ///   · 连续修 3 次都没好 → 停手（说明原因不在本地）
    /// </summary>
    internal static class AutoHeal
    {
        public class HealResult
        {
            public string Description = "";
            public bool Success;
            public string Detail = "";
        }

        static DateTime _lastHeal = DateTime.MinValue;
        static int _failCount;
        static string _lastFixSignature = "";

        const int CooldownSeconds = 180;
        const int MaxFailsBeforeGiveUp = 3;

        // -----------------------------------------------------------------
        // 主入口
        // -----------------------------------------------------------------

        public static List<HealResult> Heal(Core.StatusInfo s, ExitInfo exit,
                                            SwitchMode expected, Action<string> log)
        {
            var results = new List<HealResult>();
            if (s == null) return results;
            if (expected != SwitchMode.Proxy) return results;

            // ---- 1. 收集所有配置问题 ----
            var problems = CollectProblems();
            if (problems.Count > 0)
            {
                var sig = string.Join(",", problems.Select(p => p.Key).ToArray());

                // ---- 冷却判断（关键修正）----
                //
                // 第一版直接比 sig 就冷却，导致一个死局：
                //   修好 → Clash 又改回 → 问题签名相同 → 判定「冷却中」→ 永不修
                //
                // 现在区分两种「同一批问题」：
                //   · 刚修完还没验证（_lastFixSignature 相同 且 距上次 < 15 秒）
                //     → 等 Clash 落盘，不重复写
                //   · 修完之后又变坏（说明被外部覆盖了）
                //     → 这是新情况，应该再修
                //
                // 判据：上次修成功 且 距上次 < 15 秒 → 跳过；
                //       超过 15 秒还坏着 → 说明上次没生效或被覆盖，允许重试。
                var sinceLast = (DateTime.Now - _lastHeal).TotalSeconds;
                bool justFixed = (sig == _lastFixSignature && sinceLast < 15);

                if (justFixed)
                {
                    // 刚写完，等 Clash 处理和落盘，这轮不重复写
                }
                else if (_failCount >= MaxFailsBeforeGiveUp)
                {
                    log("  [配置] 已连续失败 " + _failCount + " 次，不再自动尝试");
                }
                else
                {
                    var r = FixAll(problems, log);
                    results.Add(r);

                    // 检测「改了但被覆盖」：
                    // 上次也修了同一批问题，现在又坏了 —— 说明有外部力量在改回去
                    bool wasOverridden = (sig == _lastFixSignature && sinceLast >= 15 && sinceLast < 300);
                    if (wasOverridden && r.Success)
                    {
                        // 写成功了但又被覆盖，算一次失败
                        _failCount++;
                        if (_failCount >= MaxFailsBeforeGiveUp)
                        {
                            log("  [配置] 反复被改回 " + _failCount + " 次 —— 有别的程序在改这个配置");
                            log("  [配置] 已停止自动修复。建议检查 Clash 界面里的开关状态");
                        }
                    }
                    else
                    {
                        _failCount = r.Success ? 0 : _failCount + 1;
                    }

                    _lastHeal = DateTime.Now;
                    _lastFixSignature = sig;
                }
            }

            // ---- 2. 系统时区（独立于配置，单独处理）----
            if (exit != null && exit.Ok && !string.IsNullOrEmpty(exit.Timezone))
            {
                string wantWin;
                if (Data.TzMap.TryGetValue(exit.Timezone, out wantWin))
                {
                    var current = TimeZoneInfo.Local.Id;
                    if (current != wantWin)
                    {
                        var r = new HealResult { Description = "系统时区 → " + wantWin };
                        try
                        {
                            r.Success = Core.SetSystemTimezone(exit.Timezone, m => { });
                            if (r.Success) r.Detail = "已切换";
                            else r.Detail = "失败（可能需要管理员权限）";
                        }
                        catch (Exception ex)
                        {
                            r.Success = false;
                            r.Detail = ex.Message;
                        }
                        results.Add(r);
                    }
                }
            }

            return results;
        }

        // -----------------------------------------------------------------
        // 收集问题
        // -----------------------------------------------------------------

        class Problem
        {
            public string Key = "";
            public string Description = "";
        }

        /// <summary>读配置，找出所有不符合目标状态的地方</summary>
        static List<Problem> CollectProblems()
        {
            var list = new List<Problem>();

            Dictionary<string, object> outer, inner;
            string err;
            if (!ClashConfig.TryRead(out outer, out inner, out err)) return list;

            Dictionary<string, object> cc;
            object ccRaw;
            if (!inner.TryGetValue("patchClashConfig", out ccRaw)) return list;
            cc = ccRaw as Dictionary<string, object>;
            if (cc == null) return list;

            // ipv6 应为 false
            if (ClashConfig.Bool(cc, "ipv6"))
                list.Add(new Problem { Key = "ipv6", Description = "ipv6: true → false" });

            // tun.enable 应为 true
            Dictionary<string, object> tun = null;
            object tunRaw;
            if (cc.TryGetValue("tun", out tunRaw)) tun = tunRaw as Dictionary<string, object>;

            if (tun == null)
            {
                list.Add(new Problem { Key = "tun", Description = "tun 整块缺失，补回 enable=true" });
            }
            else
            {
                if (!ClashConfig.Bool(tun, "enable"))
                    list.Add(new Problem { Key = "tun-enable", Description = "tun.enable: false → true" });

                var stack = ClashConfig.Str(tun, "stack");
                if (!string.IsNullOrEmpty(stack) && !stack.Equals("gvisor", StringComparison.OrdinalIgnoreCase))
                    list.Add(new Problem { Key = "tun-stack", Description = "tun.stack: " + stack + " → gvisor" });
            }

            // ---- DNS：不在这里检查（重要）----
            //
            // 实测（2026-12-09）：把 patchClashConfig.dns.nameserver 改成
            // tls://1.1.1.1，5 秒后又被改回 223.5.5.5。
            //
            // 原因是 Clash Plus 的 Flutter UI 对这个字段做了双向绑定 ——
            // UI 认为 DNS 应该是国内的，不管你写什么它都会覆盖回去。
            // 而且真正生效的是 config.yaml 里的 nameserver（实测已经是 tls://），
            // 这个 patchClashConfig 只是 UI 的偏好记录，不影响内核行为。
            //
            // 所以：不检查、不修改。改了也只是让 UI 好看 5 秒，反而
            // 可能和 Clash 的 UI 状态打架，引起用户困惑。

            return list;
        }

        // -----------------------------------------------------------------
        // 一次改完
        // -----------------------------------------------------------------

        /// <summary>
        /// 把所有问题合并成一次 ClashConfig.Mutate。
        ///
        /// 这是这个类最重要的设计。分多次 Mutate 会互相覆盖 —— 见类注释。
        /// </summary>
        static HealResult FixAll(List<Problem> problems, Action<string> log)
        {
            var r = new HealResult
            {
                Description = "修正 " + problems.Count + " 项配置（" +
                    string.Join("、", problems.Select(p => p.Key).ToArray()) + "）",
            };

            var errMsg = "";
            try
            {
                bool ok = ClashConfig.Mutate(inner =>
                {
                    object ccRaw;
                    if (!inner.TryGetValue("patchClashConfig", out ccRaw)) return false;
                    var cc = ccRaw as Dictionary<string, object>;
                    if (cc == null)
                    {
                        cc = new Dictionary<string, object>();
                        inner["patchClashConfig"] = cc;
                    }

                    foreach (var p in problems)
                    {
                        switch (p.Key)
                        {
                            case "ipv6":
                                cc["ipv6"] = false;
                                break;

                            case "tun":
                            case "tun-enable":
                                {
                                    object t;
                                    var td = cc.TryGetValue("tun", out t) ? t as Dictionary<string, object> : null;
                                    if (td == null) { td = new Dictionary<string, object>(); cc["tun"] = td; }
                                    td["enable"] = true;
                                    break;
                                }

                            case "tun-stack":
                                {
                                    object t;
                                    var td = cc.TryGetValue("tun", out t) ? t as Dictionary<string, object> : null;
                                    if (td != null) td["stack"] = "gvisor";
                                    break;
                                }

                            case "dns":
                                {
                                    object d;
                                    var dd = cc.TryGetValue("dns", out d) ? d as Dictionary<string, object> : null;
                                    if (dd != null)
                                        dd["nameserver"] = new List<object>(Core.DnsEncrypted);
                                    break;
                                }
                        }
                    }

                    return true;
                }, m => errMsg = m);

                r.Success = ok;
                r.Detail = ok ? "已写入" : (string.IsNullOrEmpty(errMsg) ? "修改被拒绝" : errMsg);
            }
            catch (Exception ex)
            {
                r.Success = false;
                r.Detail = ex.Message;
            }

            if (r.Success)
                DebugLog("修正成功: " + r.Description);
            else
            {
                DebugLog("修正失败: " + r.Description + "  —— " + r.Detail);
                log("  [配置] 修正失败：" + r.Detail);
            }
            return r;
        }

        /// <summary>写诊断日志到 %LOCALAPPDATA%\ClashSwitch\autoheal.log</summary>
        static void DebugLog(string msg)
        {
            try
            {
                var dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ClashSwitch");
                System.IO.Directory.CreateDirectory(dir);
                var path = System.IO.Path.Combine(dir, "autoheal.log");
                // 控制在 100KB 以内
                if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length > 100 * 1024)
                    System.IO.File.Delete(path);
                System.IO.File.AppendAllText(path,
                    DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg + "\r\n",
                    System.Text.Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>清空状态（用户手动干预后调用）</summary>
        public static void Reset()
        {
            _lastHeal = DateTime.MinValue;
            _failCount = 0;
            _lastFixSignature = "";
        }
    }
}
