<#
  升版本号 —— 只改一处，另外两处必须一起改，否则会不同步

  ## 为什么有这个文件

  v4.9.2 / v4.9.3 两次升级，我用的是「临时 python 脚本 str.replace」，
  而 build.ps1 那行的实际文本和我的匹配串对不上 → **replace 静默失败**，
  于是源码写 4.9.3、build.ps1 还停在 4.9.1，exe 的文件版本属性一直是旧的。

  这不是新错误 —— docs/lessons.md 9.7 就记过：「脚本里替换要有
  assert anchor in s，不能静默跳过」。我又犯了一次。

  所以升级版本号这件事本身也固化成脚本，**三处必须同时改到，
  少一处就直接报错退出**，不给自己留静默失败的空间。

  用法：
      powershell -NoProfile -ExecutionPolicy Bypass -File tools\bump.ps1 4.9.4
#>

param(
    [Parameter(Mandatory = $true)][string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    Write-Host "  版本号格式要 x.y.z，收到 '$Version'" -ForegroundColor Red
    exit 1
}

$cs = 'src\ClashSwitch.cs'
$bp = 'build.ps1'

# ---- 1. 源码里的 Version 常量 ----
$src = [IO.File]::ReadAllText((Resolve-Path $cs))
$m = [regex]::Match($src, 'public const string Version = "([\d.]+)";')
if (-not $m.Success) {
    Write-Host "  [XX] 在 $cs 里找不到 Version 常量（代码结构变了？）" -ForegroundColor Red
    exit 1
}
$old = $m.Groups[1].Value
$src = $src.Replace('public const string Version = "' + $old + '";',
                    'public const string Version = "' + $Version + '";')
[IO.File]::WriteAllText((Resolve-Path $cs), $src)
Write-Host "  源码      $old -> $Version"

# ---- 2. build.ps1 里的 $ver（记得带 .0，那是 FileVersion） ----
$b = [IO.File]::ReadAllText((Resolve-Path $bp))
$mb = [regex]::Match($b, "\`$ver = '([\d.]+)\.0'")
if (-not $mb.Success) {
    Write-Host "  [XX] 在 $bp 里找不到 `$ver = 'x.y.z.0' 这一行" -ForegroundColor Red
    exit 1
}
$oldB = $mb.Groups[1].Value
$b = $b.Replace("`$ver = '$oldB.0'", "`$ver = '$Version.0'")
[IO.File]::WriteAllText((Resolve-Path $bp), $b)
Write-Host "  build.ps1 $oldB -> $Version"

# ---- 3. 读回来验证，不许靠「我以为改到了」 ----
$check1 = [regex]::Match([IO.File]::ReadAllText((Resolve-Path $cs)),
                         'public const string Version = "([\d.]+)";').Groups[1].Value
$check2 = [regex]::Match([IO.File]::ReadAllText((Resolve-Path $bp)),
                         "\`$ver = '([\d.]+)\.0'").Groups[1].Value
if ($check1 -ne $Version -or $check2 -ne $Version) {
    Write-Host "  [XX] 写回后校验失败：源码=$check1  build.ps1=$check2" -ForegroundColor Red
    exit 1
}

Write-Host ''
Write-Host "  两处已同步到 $Version，下一步：" -ForegroundColor Green
Write-Host '    powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1'
Write-Host '    powershell -NoProfile -ExecutionPolicy Bypass -File tools\regress.ps1'
