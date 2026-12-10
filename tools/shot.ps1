# 截图 ClashSwitch 窗口
#   用法: powershell -NoProfile -ExecutionPolicy Bypass -File tools\shot.ps1 [-Out x.png] [-Click 按钮文字]
#
# 两个坑（都踩过）：
#   1. 不能用 CopyFromScreen —— 被别的窗口遮住就截错内容。用 PrintWindow(hwnd, hdc, 2)。
#   2. 从非交互式会话 Start-Process 起来的进程，窗口可能是隐藏的
#      （STARTUPINFO 的 wShowWindow 被继承成隐藏/最小化，触发 Resize → 收进托盘）。
#      所以这里先 EnumWindows 找到 hwnd，再强制 SW_SHOW + 前置。
param(
    [string]$Out = "$env:TEMP\clashswitch.png",
    [string]$Click = ""
)

Add-Type -AssemblyName System.Drawing

if (-not ('WinShot' -as [type])) {
    Add-Type @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class WinShot {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    // 必须用 PostMessage 而不是 SendMessage：
    // SendMessage 是同步的，如果按钮的处理函数里 ShowDialog() 开了模态窗口，
    // 这个调用要等模态窗口关掉才返回 —— 脚本就会挂在这里（踩过，卡 120 秒）。
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EnumProc f, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

    /// <summary>按文字找子孙控件（WinForms 按钮的文字就是窗口文字）</summary>
    public static IntPtr FindChild(IntPtr parent, string text) {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(parent, (h, l) => {
            var t = new StringBuilder(512); GetWindowTextW(h, t, 512);
            if (t.ToString() == text) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static IntPtr Find(string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            var t = new StringBuilder(512); GetWindowTextW(h, t, 512);
            var c = new StringBuilder(256); GetClassNameW(h, c, 256);
            if (t.ToString() == title && c.ToString().StartsWith("WindowsForms")) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static List<string> All() {
        var r = new List<string>();
        EnumWindows((h, l) => {
            var t = new StringBuilder(512); GetWindowTextW(h, t, 512);
            var c = new StringBuilder(256); GetClassNameW(h, c, 256);
            r.Add((IsWindowVisible(h) ? "V" : "-") + "|" + c + "|" + t);
            return true;
        }, IntPtr.Zero);
        return r;
    }
}
'@
}

$h = [WinShot]::Find('Clash 一键切换')
if ($h -eq [IntPtr]::Zero) {
    Write-Host "找不到窗口。当前所有顶层窗口："
    [WinShot]::All() | Where-Object { $_ -match '\|[^|]+$' } | Select-Object -First 40 | ForEach-Object { Write-Host "  $_" }
    exit 1
}

[WinShot]::ShowWindow($h, 5) | Out-Null    # SW_SHOW
[WinShot]::ShowWindow($h, 9) | Out-Null    # SW_RESTORE
[WinShot]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 700

# 可选：按文字点一个按钮（日志区下方那排）
if ($Click -ne "") {
    Write-Host "尝试点击: $Click"
    $child = [WinShot]::FindChild($h, $Click)
    if ($child -ne [IntPtr]::Zero) {
        [WinShot]::PostMessage($child, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
        Write-Host "  已 POST BM_CLICK"
        Start-Sleep -Seconds 6
    } else {
        Write-Host "  没找到这个文字的控件（先把文字改成控件 Text 再试）"
    }
}

$r = New-Object WinShot+RECT
[WinShot]::GetWindowRect($h, [ref]$r) | Out-Null
$w = [int]$r.R - [int]$r.L
$hh = [int]$r.B - [int]$r.T
Write-Host "窗口 ${w}x${hh}"

$bmp = New-Object System.Drawing.Bitmap($w, $hh)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
[WinShot]::PrintWindow($h, $hdc, 2) | Out-Null
$g.ReleaseHdc($hdc)
$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Host "已保存: $Out"
