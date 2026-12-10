# 截 ClashSwitch 的任意窗口（按标题）
#   用法: powershell -NoProfile -ExecutionPolicy Bypass -File tools\shotany.ps1 -Title "使用教程" -Out x.png
param(
    [Parameter(Mandatory=$true)][string]$Title,
    [string]$Out = "$env:TEMP\shot.png"
)

Add-Type -AssemblyName System.Drawing

if (-not ('WinAny' -as [type])) {
    Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public class WinAny {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

    public static IntPtr Find(string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            var t = new StringBuilder(512); GetWindowTextW(h, t, 512);
            var c = new StringBuilder(256); GetClassNameW(h, c, 256);
            if (IsWindowVisible(h) && t.ToString() == title && c.ToString().StartsWith("WindowsForms")) {
                found = h; return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@
}

$h = [WinAny]::Find($Title)
if ($h -eq [IntPtr]::Zero) { Write-Host "找不到可见窗口: $Title"; exit 1 }

$r = New-Object WinAny+RECT
[WinAny]::GetWindowRect($h, [ref]$r) | Out-Null
$w = [int]$r.R - [int]$r.L
$hh = [int]$r.B - [int]$r.T

$bmp = New-Object System.Drawing.Bitmap($w, $hh)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
[WinAny]::PrintWindow($h, $hdc, 2) | Out-Null
$g.ReleaseHdc($hdc)
$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Host "已保存 ${w}x${hh}: $Out"
