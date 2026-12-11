<#
  一条命令发版

  ## 为什么有这个脚本

  以前发版是手工一串命令，其中两个环节会造临时文件：

    %TEMP%\m495.txt   ← 多行中文 commit message（git commit -F）
    %TEMP%\rn495.md   ← release notes（gh release create --notes-file）

  写完就忘了删，一次会话留下 42 个文件。

  现在 release notes 必须是 `docs/releases/<tag>.md`（进版本控制），
  这个脚本负责：校验 → 打包 → 打 tag → 建 Release → **清临时文件**。

  用法：
      powershell -NoProfile -ExecutionPolicy Bypass -File tools\release.ps1 v4.9.6
      powershell ... -File tools\release.ps1 v4.9.6 -SkipRegress
#>

param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [switch]$SkipRegress
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if ($Tag -notmatch '^v\d+\.\d+\.\d+$') {
    Write-Host "  tag 格式要 vX.Y.Z，收到 '$Tag'" -ForegroundColor Red
    exit 1
}

$exe = Join-Path $root 'dist\ClashSwitch.exe'
$notes = Join-Path $root "docs\releases\$Tag.md"

# =====================================================================
Write-Host ''
Write-Host '── 1. 前置检查 ──' -ForegroundColor Cyan

if (-not (Test-Path $exe)) {
    Write-Host "  [XX] 找不到 $exe —— 先跑 build.ps1" -ForegroundColor Red
    exit 1
}
Write-Host ("  [OK] exe 存在（{0:N0} 字节）" -f (Get-Item $exe).Length) -ForegroundColor Green

# 版本号必须和 tag 一致
$srcVer = (Select-String -Path 'src\ClashSwitch.cs' -Pattern 'public const string Version = "([\d.]+)"' |
           Select-Object -First 1).Matches[0].Groups[1].Value
if ("v$srcVer" -ne $Tag) {
    Write-Host "  [XX] 源码版本是 $srcVer，但 tag 是 $Tag" -ForegroundColor Red
    Write-Host "       先跑: tools\bump.ps1 $($Tag.TrimStart('v'))" -ForegroundColor DarkGray
    exit 1
}
Write-Host "  [OK] 版本一致：$srcVer" -ForegroundColor Green

# release notes 必须存在 —— 这是这个脚本存在的主要理由
if (-not (Test-Path $notes)) {
    Write-Host "  [XX] 缺少发版说明：docs\releases\$Tag.md" -ForegroundColor Red
    Write-Host "       先写说明再发。不要发一个没有说明的版本。" -ForegroundColor DarkGray
    exit 1
}
$notesLen = (Get-Item $notes).Length
if ($notesLen -lt 200) {
    Write-Host "  [XX] 说明只有 $notesLen 字节，太短了 —— 是不是忘了写内容？" -ForegroundColor Red
    exit 1
}
Write-Host "  [OK] 发版说明 $notesLen 字节" -ForegroundColor Green

# =====================================================================
if (-not $SkipRegress) {
    Write-Host ''
    Write-Host '── 2. 回归 ──' -ForegroundColor Cyan
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\regress.ps1')
    if ($LASTEXITCODE -ne 0) {
        Write-Host ''
        Write-Host "  [XX] 回归失败（exit=$LASTEXITCODE），不发版" -ForegroundColor Red
        exit 1
    }
}

# =====================================================================
Write-Host ''
Write-Host '── 3. 打包 ──' -ForegroundColor Cyan

Add-Type -AssemblyName System.IO.Compression.FileSystem
$stage = Join-Path $env:TEMP "rel-$Tag\clash-switch"
Remove-Item (Join-Path $env:TEMP "rel-$Tag") -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $stage | Out-Null

foreach ($f in (git ls-files)) {
    $dst = Join-Path $stage $f
    $d = Split-Path $dst -Parent
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
    Copy-Item -LiteralPath $f -Destination $dst -Force
}
Copy-Item $exe (Join-Path $stage 'ClashSwitch.exe')

$zip = Join-Path $root "dist\Clash-Switch-$Tag.zip"
Remove-Item $zip -Force -ErrorAction SilentlyContinue
Compress-Archive -Path $stage -DestinationPath $zip -CompressionLevel Optimal
Remove-Item (Join-Path $env:TEMP "rel-$Tag") -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ("  [OK] zip {0:N0} 字节" -f (Get-Item $zip).Length) -ForegroundColor Green

# 打包后必须复查脱敏 —— zip 是唯一会真的发出去的东西
# 用 tools\leakscan.ps1（判断规则统一维护在那里，避免三处实现漂移）
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\leakscan.ps1') -Zip $zip
if ($LASTEXITCODE -ne 0) {
    Write-Host ''
    Write-Host '  [XX] zip 里有真实 IP —— 不发版' -ForegroundColor Red
    Write-Host '       修掉之后重新打包。别用 --no-mask 绕过，那是自欺欺人。' -ForegroundColor DarkGray
    exit 1
}
Write-Host '  [OK] zip 脱敏复查通过' -ForegroundColor Green

# =====================================================================
Write-Host ''
Write-Host '── 4. 打 tag + 建 Release ──' -ForegroundColor Cyan

$head = (git rev-parse HEAD).Trim()

# 查 tag 是否存在。
#
# 坑：gh api 对不存在的 ref 返回 404，而脚本开了
# `$ErrorActionPreference = 'Stop'`，PowerShell 会把 stderr 当成终止性错误
# 直接抛出 —— 结果「tag 不存在」这个**正常路径**反而让脚本崩了。
#
# 正确做法：临时把 stderr 重定向吞掉 + 关掉 Stop，只信 $LASTEXITCODE。
$tagExists = $false
$prevEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
try {
    & gh api "repos/Axieyun/clash-switch/git/refs/tags/$Tag" 2>$null | Out-Null
    $tagExists = ($LASTEXITCODE -eq 0)
} catch {
    $tagExists = $false
} finally {
    $ErrorActionPreference = $prevEap
}

if ($tagExists) {
    Write-Host "  [!!] tag $Tag 已存在，跳过创建" -ForegroundColor Yellow
} else {
    & gh api -X POST 'repos/Axieyun/clash-switch/git/refs' -f "ref=refs/tags/$Tag" -f "sha=$head" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Host "  [XX] 建 tag 失败" -ForegroundColor Red
        exit 1
    }
    Write-Host "  [OK] tag $Tag -> $($head.Substring(0,7))" -ForegroundColor Green
}

$titleLine = (Get-Content $notes -TotalCount 1)
& gh release create $Tag $exe $zip --repo Axieyun/clash-switch --title $titleLine --notes-file $notes
if ($LASTEXITCODE -ne 0) {
    Write-Host "  [XX] Release 创建失败" -ForegroundColor Red
    exit 1
}
Write-Host "  [OK] https://github.com/Axieyun/clash-switch/releases/tag/$Tag" -ForegroundColor Green

# =====================================================================
Write-Host ''
Write-Host '── 5. 清理临时文件 ──' -ForegroundColor Cyan

$junk = Get-ChildItem $env:TEMP -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^(m|msg|notes|rn)\d*\.(txt|md)$' -or
                       $_.Name -match '^leakchk-' -or
                       $_.Name -match '^rel-v' -or
                       $_.Name -match '^(chkzip|leak|sw2?|fix)\.' }
if ($junk) {
    $junk | Remove-Item -Force -ErrorAction SilentlyContinue
    Write-Host ("  [OK] 清掉 {0} 个临时文件" -f $junk.Count) -ForegroundColor Green
} else {
    Write-Host '  [OK] 没有残留临时文件' -ForegroundColor Green
}

Write-Host ''
Write-Host "  发版完成：$Tag" -ForegroundColor Green
Write-Host ''
