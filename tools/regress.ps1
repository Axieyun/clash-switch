<#
  回归测试 —— 提交前跑这一条

  ## 为什么有这个文件

  见 docs/lessons.md 第十章。背景是 v4.6.1 → v4.9.3 之间，
  有 2 个版本是在修我自己上一轮引入的回归（提权重启双杀、心跳拖慢 UI）。

  根因不是「改错了」，而是：
    · 每次验证都是临时手写 PowerShell，写完就扔
    · 判据是「这个功能能不能用」，不是「什么条件下它会不能用」
    · 用自己编的指标（CPU 秒数）当证据，而不是用户感知（点得动不）

  所以把这些检测固化下来。判据一律写成**失败条件**。

  用法：
      powershell -NoProfile -ExecutionPolicy Bypass -File tools\regress.ps1
      powershell ... -File tools\regress.ps1 -SkipUi        # 跳过 40 秒的卡顿测量
      powershell ... -File tools\regress.ps1 -Fast          # 全部加速版（时间预算紧时）

  退出码：0 全过 / 1 有失败
#>

param(
    [switch]$SkipUi,
    [switch]$Fast
)

$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$exe = Join-Path $root 'dist\ClashSwitch.exe'
$fail = 0
$pass = 0

function Section($t) {
    Write-Host ''
    Write-Host ('─' * 62) -ForegroundColor DarkGray
    Write-Host "  $t" -ForegroundColor Cyan
    Write-Host ('─' * 62) -ForegroundColor DarkGray
}
function Ok($m)   { $script:pass++; Write-Host "  [OK] $m" -ForegroundColor Green }
function Bad($m)  { $script:fail++; Write-Host "  [XX] $m" -ForegroundColor Red }
function Info($m) { Write-Host "       $m" -ForegroundColor DarkGray }

function Kill-App {
    Get-Process ClashSwitch -ErrorAction SilentlyContinue | ForEach-Object {
        try { $_.Kill() } catch { }
    }
    Start-Sleep -Milliseconds 500
}

$CSharp = @'
using System;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class RG {
    delegate bool EP(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EP f, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EP f, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern int GetWindowRgn(IntPtr h, IntPtr rgn);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateRectRgn(int a, int b, int c, int d);
    [DllImport("gdi32.dll")] public static extern int GetRgnBox(IntPtr r, out RECT box);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

    public static IntPtr FormByPid(int pid) {
        IntPtr f = IntPtr.Zero;
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == (uint)pid) {
                var t = new StringBuilder(512); GetWindowTextW(h, t, 512);
                var c = new StringBuilder(256); GetClassNameW(h, c, 256);
                if (t.ToString() == "Clash 一键切换" && c.ToString().StartsWith("WindowsForms")) { f = h; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return f;
    }

    public static IntPtr FormAny() {
        IntPtr f = IntPtr.Zero;
        EnumWindows((h, l) => {
            var t = new StringBuilder(512); GetWindowTextW(h, t, 512);
            var c = new StringBuilder(256); GetClassNameW(h, c, 256);
            if (t.ToString() == "Clash 一键切换" && c.ToString().StartsWith("WindowsForms")) { f = h; return false; }
            return true;
        }, IntPtr.Zero);
        return f;
    }

    public static IntPtr BtnByText(IntPtr p, string x) {
        IntPtr f = IntPtr.Zero;
        EnumChildWindows(p, (h, l) => {
            var t = new StringBuilder(512); GetWindowTextW(h, t, 512);
            if (t.ToString() == x) { f = h; return false; }
            return true;
        }, IntPtr.Zero);
        return f;
    }

    public static int ClientW(IntPtr h) { RECT r; GetClientRect(h, out r); return r.R - r.L; }
    public static int ClientH(IntPtr h) { RECT r; GetClientRect(h, out r); return r.B - r.T; }

    /// <summary>圆角裁剪区域尺寸，用来验证它跟客户区一致</summary>
    public static string RgnSize(IntPtr h) {
        var r = CreateRectRgn(0, 0, 0, 0);
        int t = GetWindowRgn(h, r);
        if (t == 0) { DeleteObject(r); return "none"; }
        RECT b; GetRgnBox(r, out b); DeleteObject(r);
        return (b.R - b.L) + "x" + (b.B - b.T);
    }

    /// <summary>有文本、但右边缘/下边缘超出客户区的控件</summary>
    public static List<string> Overflow(IntPtr f, int cw, int ch) {
        var res = new List<string>();
        RECT fr; GetWindowRect(f, out fr);
        EnumChildWindows(f, (h, l) => {
            var tx = new StringBuilder(80); GetWindowTextW(h, tx, 80);
            if (tx.Length == 0) return true;
            RECT b; GetWindowRect(h, out b);
            int relR = b.R - fr.L, relB = b.B - fr.T;
            if (relR > cw + 1 || relB > ch + 1) res.Add(tx.ToString());
            return true;
        }, IntPtr.Zero);
        return res;
    }

    /// <summary>戳一次 UI 线程；返回耗时，-1 表示超时（真卡住了）</summary>
    public static long Ping(IntPtr h, uint timeoutMs) {
        IntPtr r;
        var sw = Stopwatch.StartNew();
        IntPtr ok = SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0x0002, timeoutMs, out r);
        sw.Stop();
        return ok == IntPtr.Zero ? -1 : sw.ElapsedMilliseconds;
    }
}
'@

try { Add-Type -TypeDefinition $CSharp -ErrorAction Stop } catch {
    Write-Host "  [XX] 辅助类型编译失败: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

# =====================================================================
Section '1. 前置：产物与版本一致性'

if (-not (Test-Path $exe)) {
    Bad "找不到 $exe —— 先跑 build.ps1"
    Write-Host ''
    Write-Host "  共 $pass 通过 / $fail 失败" -ForegroundColor Red
    exit 1
}
Ok "dist\ClashSwitch.exe 存在（$('{0:N0}' -f (Get-Item $exe).Length) 字节）"

$srcVer = (Select-String -Path 'src\ClashSwitch.cs' -Pattern 'public const string Version = "([\d.]+)"' |
           Select-Object -First 1).Matches[0].Groups[1].Value
$bldVer = (Select-String -Path 'build.ps1' -Pattern "\`$ver = '([\d.]+)\.0'" |
           Select-Object -First 1).Matches[0].Groups[1].Value
if ($srcVer -eq $bldVer) { Ok "版本一致：$srcVer" }
else { Bad "版本不一致：源码 $srcVer / build.ps1 $bldVer" }

$reported = (& $exe --version 2>&1 | Out-String).Trim()
if ($reported -match [regex]::Escape($srcVer)) { Ok "exe 自报版本：$reported" }
else { Bad "exe 自报 '$reported'，源码是 $srcVer（忘了重新编译？）" }

# =====================================================================
Section '2. CLI 冒烟（每个都必须 exit=0）'

foreach ($arg in @('--version', '--lang-status', '--ip-risk 1.1.1.1')) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe
    $psi.Arguments = $arg
    # 必须 UseShellExecute = $false。
    # 原来写 $true：ShellExecute 走系统外壳，Process.Start 返回的是**外壳进程**
    # 而不是被启动的程序，WaitForExit 永远等不到。实测 $true 时 5 秒超时返回
    # False，$false 时 0.08 秒就 exit=0 —— 真实 CLI 全被误报成「超时 90 秒」，
    # 把人往程序 bug 上引。
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $p = [System.Diagnostics.Process]::Start($psi)
    # 先异步读走输出：否则子进程写满管道会阻塞，和 WaitForExit 互相等死
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit(90000)) { bad = $true; $p.Kill(); Bad "$arg 超时 90 秒" }
    elseif ($p.ExitCode -eq 0) { Ok "$arg  exit=0" }
    else { Bad "$arg  exit=$($p.ExitCode)" }
}

# =====================================================================
Section '3. JSON 手术单测（RemoveJsonStr 不许写空值）'

$t = Join-Path $env:TEMP ('rg-json-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $t | Out-Null
$jsonTest = @'
using System;
using System.Text.RegularExpressions;
class T {
    // 必须与 src/ClashSwitch.cs 里的 RemoveJsonStr 保持一致
    static string RemoveJsonStr(string json, string name) {
        var fieldRe = "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"";
        if (!Regex.IsMatch(json, fieldRe)) return json;
        var a = Regex.Replace(json, "\\{\\s*" + fieldRe + "\\s*\\}", "{}");
        if (a != json) return a;
        a = Regex.Replace(json, "\\s*" + fieldRe + "\\s*,", "");
        if (a != json) return a;
        a = Regex.Replace(json, ",\\s*" + fieldRe, "");
        if (a != json) return a;
        return json;
    }
    static int bad = 0;
    static void C(string label, string inp, string exp, string f) {
        var got = RemoveJsonStr(inp, f);
        if (got == exp) Console.WriteLine("  ok   " + label);
        else { bad++; Console.WriteLine("  FAIL " + label + "\n       in : " + inp + "\n       exp: " + exp + "\n       got: " + got); }
    }
    static void Main() {
        C("唯一成员", "{\"intl\":{\"app_locale\":\"ja\"}}", "{\"intl\":{}}", "app_locale");
        C("唯一成员且空串", "{\"intl\":{\"app_locale\":\"\"}}", "{\"intl\":{}}", "app_locale");
        C("后有逗号", "{\"intl\":{\"app_locale\":\"ja\",\"x\":1}}", "{\"intl\":{\"x\":1}}", "app_locale");
        C("前有逗号", "{\"intl\":{\"x\":1,\"app_locale\":\"ja\"}}", "{\"intl\":{\"x\":1}}", "app_locale");
        C("不存在", "{\"intl\":{\"x\":1}}", "{\"intl\":{\"x\":1}}", "app_locale");
        // 最重要的回归：绝不能把删除写成空字符串
        var r = RemoveJsonStr("{\"intl\":{\"app_locale\":\"ja\"}}", "app_locale");
        if (r.Contains("\"app_locale\":\"\"")) { bad++; Console.WriteLine("  FAIL 又写出空串了"); }
        else Console.WriteLine("  ok   没有写出空串");
        Environment.Exit(bad == 0 ? 0 : 1);
    }
}
'@
Set-Content -Path (Join-Path $t 'T.cs') -Value $jsonTest -Encoding UTF8
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /out:"$t\T.exe" "$t\T.cs" 2>&1 | Out-Null
if (-not (Test-Path "$t\T.exe")) { Bad 'JSON 单测编译失败' }
else {
    $out = & "$t\T.exe" 2>&1
    $out | Where-Object { $_ -match 'FAIL' } | ForEach-Object { Bad $_.Trim() }
    if (($out | Where-Object { $_ -match '^\s+ok' }).Count -ge 6) { Ok 'RemoveJsonStr 六个分支全过（含「绝不写空串」）' }
}
Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue

# =====================================================================
Section '4. 单实例与提权重启矩阵'

Kill-App
$a = Start-Process -FilePath $exe -PassThru -WindowStyle Normal
Start-Sleep -Seconds 5
if ($a.HasExited) { Bad '基线实例没起来' }
else {
    Ok "基线实例 PID=$($a.Id) 正常启动"

    # 4a 普通双击：第二个必须让路
    $b = Start-Process -FilePath $exe -PassThru -WindowStyle Normal
    Start-Sleep -Seconds 8
    $a.Refresh(); $b.Refresh()
    if ($a.HasExited) { Bad '4a 第一个实例被第二个挤掉了' }
    elseif (-not $b.HasExited) { Bad '4a 第二个实例没让路（应该退出）' }
    else { Ok '4a 普通双击：第二个正确让路，第一个存活' }

    # 4b 交接：新实例带 --elevated-relaunch，旧实例 3 秒后消失 → 新实例必须接管
    $c = Start-Process -FilePath $exe -ArgumentList '--elevated-relaunch' -PassThru -WindowStyle Normal
    Start-Sleep -Seconds 3
    try { $a.Kill() } catch { }
    Start-Sleep -Seconds 6
    $c.Refresh()
    if ($c.HasExited) { Bad '4b 交接来的实例死了（就是 v4.6.1 那个双杀 bug）' }
    else {
        $h = [RG]::FormByPid($c.Id)
        if ($h -eq [IntPtr]::Zero) { Bad '4b 交接实例活着但没有窗口' }
        else { Ok '4b 提权交接：新实例接管成功且有窗口' }
    }
    try { $c.Kill() } catch { }

    # 4c 交接来的但旧的一直不退 → 20 秒后必须硬接管（不能什么都不剩）
    Kill-App
    $d = Start-Process -FilePath $exe -PassThru -WindowStyle Normal
    Start-Sleep -Seconds 4
    $e = Start-Process -FilePath $exe -ArgumentList '--elevated-relaunch' -PassThru -WindowStyle Normal
    Write-Host '       4c 需要等 22 秒（验证硬接管）…' -ForegroundColor DarkGray
    Start-Sleep -Seconds 22
    $e.Refresh()
    if ($e.HasExited) { Bad '4c 交接实例在旧实例不退时放弃了（应该硬接管）' }
    else { Ok '4c 旧实例不退时，交接实例 20 秒后硬接管' }
}

# =====================================================================
Section '5. 窗口缩放矩阵（圆角区域 == 客户区、无控件溢出）'

Kill-App
$g = Start-Process -FilePath $exe -PassThru -WindowStyle Normal
Start-Sleep -Seconds 6
$h = [RG]::FormByPid($g.Id)
if ($h -eq [IntPtr]::Zero) { Bad '缩放测试：找不到主窗口' }
else {
    $sizes = if ($Fast) { @(@(940, 900), @(1300, 900)) } else { @(@(900, 760), @(940, 900), @(1300, 900), @(1600, 1000)) }
    foreach ($sz in $sizes) {
        [RG]::SetWindowPos($h, [IntPtr]::Zero, 12, 12, $sz[0], $sz[1], 0x0004) | Out-Null
        Start-Sleep -Milliseconds 800
        $cw = [RG]::ClientW($h); $ch = [RG]::ClientH($h)
        $rgn = [RG]::RgnSize($h)
        $over = [RG]::Overflow($h, $cw, $ch)
        $label = "$($sz[0])x$($sz[1])"
        if ($rgn -ne 'none' -and $rgn -ne "${cw}x${ch}") {
            Bad "$label 圆角区域 $rgn ≠ 客户区 ${cw}x${ch}"
        } elseif ($over.Count -gt 0) {
            Bad "$label 有 $($over.Count) 个控件溢出（例：$($over[0])）"
        } else {
            Ok "$label 区域 $rgn / 客户区 ${cw}x${ch} / 无溢出"
        }
    }
}
try { $g.Kill() } catch { }

# =====================================================================
Section '6. UI 卡顿（用户感知的指标，不是 CPU）'

if ($SkipUi) {
    Info '已跳过（-SkipUi）'
} else {
    Kill-App
    $u = Start-Process -FilePath $exe -PassThru -WindowStyle Normal
    Start-Sleep -Seconds 10
    $h = [RG]::FormByPid($u.Id)
    if ($h -eq [IntPtr]::Zero) { Bad '卡顿测试：找不到主窗口' }
    else {
        $secs = if ($Fast) { 15 } else { 40 }
        Write-Host "       量 ${secs} 秒，判据：不允许出现 > 300ms 的未响应" -ForegroundColor DarkGray
        # 心跳 4s + 出口查询 12s 都在这段时间里跑
        $worst = 0; $stalls = 0
        for ($i = 0; $i -lt ($secs * 10); $i++) {
            $ms = [RG]::Ping($h, 5000)
            if ($ms -lt 0) { $stalls++; $worst = 99999 }
            elseif ($ms -gt 300) { $stalls++; if ($ms -gt $worst) { $worst = $ms } }
            Start-Sleep -Milliseconds 100
        }
        if ($stalls -eq 0) { Ok "${secs} 秒内 0 次卡顿（最长 < 300ms）" }
        else { Bad "${secs} 秒内卡 $stalls 次，最长 $worst ms —— 又有重活跑在 UI 线程上" }
    }
    try { $u.Kill() } catch { }
}

# =====================================================================
Section '7. 脱敏（真实 IP / 账号信息一律不许进仓库）'

# ---- 7a. 真实 IP：用 leakscan.ps1 扫全仓库 ----
#
# 这里原来是硬编码黑名单（`\b54\.249\.` 之类）。后来废弃了，两个原因：
#
#   1. **漏报**：黑名单只能抓已知的那几段。新节点、新机场的光段全抓不到。
#      「只检查已知坏样本」等于没检查。
#
#   2. **误报**：docs/releases 里的历史发版说明中，真实 IP 已经被打成
#      `54.249.*.*` —— 那是**脱敏后的结果**，不是泄漏。但黑名单只匹配前缀，
#      照样报错。误报多了人就会忽略告警，那等于没有告警。
#
# 现在统一用 tools\leakscan.ps1：它按 RFC 分类（保留段 / 私网 / 公共 DNS /
# 版本号 / Clash fake-ip 全部排除），只看真正像公网出口的地址。
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\leakscan.ps1') -Path $root
if ($LASTEXITCODE -eq 0) {
    Ok '仓库内无真实 IP（leakscan 全仓库扫描）'
} else {
    Bad '仓库里有真实 IP（见上）'
}

# ---- 7c. 账号/域名类敏感串 ----
#
# 这类不是 IP，leakscan 管不到，仍然用黑名单。这些是**确定不该出现**的
# 具体标识（机场域名、订阅 UUID、商家名），不会随节点变化而漏。
$patterns = @(
    '2406:da14', 'MangoProxy', 'jp2haozu', '63b3320d-b83c'
)
$hit = 0
foreach ($p in $patterns) {
    # 排除扫描器自身 —— 它写着这些模式串，不排除会永远自匹配
    $r = & fastsh run "rg -n '$p' . --glob '!dist/**' --glob '!.git/**' --glob '!tools/regress.ps1' --glob '!tools/leakscan.ps1'" 2>&1
    if ($LASTEXITCODE -eq 0 -and $r) { $hit++; Bad "命中 $p :"; $r | Select-Object -First 3 | ForEach-Object { Info $_ } }
}
if ($hit -eq 0) { Ok "仓库内无账号类敏感串（扫了 $($patterns.Count) 个模式）" }

# ---- 7b. 运行时输出文件必须脱敏 ----
# 这些 .txt 是 CLI 跑出来的，不进 git（dist/ 被 .gitignore 挡着），
# 但它们躺在用户磁盘上 —— 打包发出去就泄漏。所以脱敏要在这里守住。
# 判断规则统一维护在 tools\leakscan.ps1，不在这里重写一遍。
Write-Host ''
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\leakscan.ps1') -Path (Join-Path $root 'dist')
if ($LASTEXITCODE -eq 0) {
    Ok '运行时输出文件已脱敏（dist 全目录扫描）'
} else {
    Bad 'dist 下有未脱敏的真实 IP（见上）'
}

# =====================================================================
Section '8. 设置文件 schema 迁移'

$settingsCli = & $exe --settings 2>&1 | Out-String
if ($settingsCli -match 'schema_version\s+=\s+(\d+)') {
    $sv = $Matches[1]
    if ($sv -eq '1') { Ok "settings schema_version = 1（当前版本）" }
    else { Bad "settings schema_version = $sv，期望 1" }
} else {
    Bad '--settings 没输出 schema_version（迁移逻辑没接上？）'
}
if ($settingsCli -match '\[!!\]') {
    Bad '设置文件版本不兼容 —— 本次用的是默认值（见上面提示）'
}

# =====================================================================
Section '9. 环境快照（改动前后应一致）'

# 这一步是防「改 A 把 B 弄坏」的机器判据。
# 逻辑：存一份当前基线 → 立刻再比一次 → 必须完全一致。
# 如果连「什么都没改，比两次」都对不上，说明采集本身不稳定，
# 那快照就没法用来判断回归 —— 比有 bug 更糟。
$snapPath = Join-Path $env:TEMP ('snap-regress-' + [guid]::NewGuid().ToString('N').Substring(0, 6) + '.txt')
& $exe --snapshot save $snapPath 2>&1 | Out-Null
if (-not (Test-Path $snapPath)) {
    Bad '--snapshot save 没生成文件'
} else {
    $lines = ([IO.File]::ReadAllLines($snapPath) | Where-Object { $_ -notmatch '^#' -and $_ -ne '' }).Count
    Ok "快照已保存（$lines 个字段）"

    & $exe --snapshot diff $snapPath 2>&1 | Out-Null
    $code = $LASTEXITCODE
    if ($code -eq 0) { Ok '立刻重比：完全一致（采集稳定）' }
    else { Bad "立刻重比就有差异（exit=$code）—— 快照采集不稳定，没法当回归基线用" }
}
Remove-Item $snapPath -Force -ErrorAction SilentlyContinue

# 危险检测的单元验证：手工造一份「TUN 掉了」的基线，必须被判危险（exit=3）
$badBase = Join-Path $env:TEMP ('snap-bad-' + [guid]::NewGuid().ToString('N').Substring(0, 6) + '.txt')
$cap = & $exe --snapshot show 2>&1 | Out-String
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('format=1')
[void]$sb.AppendLine('exe_version=test')
[void]$sb.AppendLine('captured_at=test')
[void]$sb.AppendLine('exit_ip=')
[void]$sb.AppendLine('exit_where=')
[void]$sb.AppendLine('status.ok=1')
[void]$sb.AppendLine('tun.adapter_exists=1')      # 基线说「有」
[void]$sb.AppendLine('tun.config_enabled=1')
[void]$sb.AppendLine('net.proxy_enabled=1')
[void]$sb.AppendLine('net.dns=加密 IP 型 (tls://1.1.1.1)')
[IO.File]::WriteAllText($badBase, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))
& $exe --snapshot diff $badBase 2>&1 | Out-Null
if ($LASTEXITCODE -eq 3) { Ok '危险检测有效（TUN 从有到无 → exit=3）' }
else { Bad "危险检测没生效（期望 exit=3，实际 $LASTEXITCODE）" }
Remove-Item $badBase -Force -ErrorAction SilentlyContinue

# =====================================================================
Kill-App
Write-Host ''
Write-Host ('─' * 62) -ForegroundColor DarkGray
if ($fail -eq 0) {
    Write-Host "  全部通过（$pass 项）" -ForegroundColor Green
    Write-Host ('─' * 62) -ForegroundColor DarkGray
    exit 0
} else {
    Write-Host "  $pass 通过 / $fail 失败" -ForegroundColor Red
    Write-Host ('─' * 62) -ForegroundColor DarkGray
    exit 1
}
