# One-line installer for Windows
#
# Usage (PowerShell):
#   irm https://raw.githubusercontent.com/Axieyun/clash-switch/main/install.ps1 | iex
#
# Or download and run:
#   .\install.ps1
#
# Installs to %LOCALAPPDATA%\clash-switch by default.
# Override with:  .\install.ps1 -Target 'D:\MyTools\clash-switch'

[CmdletBinding()]
param(
  [string]$Target = (Join-Path $env:LOCALAPPDATA 'clash-switch'),
  [string]$Branch = 'main',
  [switch]$NoShortcut
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

$Repo = 'Axieyun/clash-switch'
$Files = @(
  'clash_switch.ps1',
  'menu_text.ps1',
  'start.cmd',
  'README.md',
  'README.zh-CN.md',
  'LICENSE'
)

function Write-Step($msg) { Write-Host "  $msg" -ForegroundColor Cyan }
function Write-Ok($msg) { Write-Host "  [OK] $msg" -ForegroundColor Green }
function Write-Warn2($msg) { Write-Host "  [!!] $msg" -ForegroundColor Yellow }

Write-Host ''
Write-Host '==============================================================' -ForegroundColor White
Write-Host '  Clash Switch Installer' -ForegroundColor White
Write-Host '==============================================================' -ForegroundColor White
Write-Host ''
Write-Host "  Repo   : $Repo" -ForegroundColor DarkGray
Write-Host "  Branch : $Branch" -ForegroundColor DarkGray
Write-Host "  Target : $Target" -ForegroundColor DarkGray
Write-Host ''

# ---------------------------------------------------------------------------
# Download
# ---------------------------------------------------------------------------
Write-Step 'Creating target directory'
if (-not (Test-Path $Target)) {
  New-Item -ItemType Directory -Path $Target -Force | Out-Null
}
Write-Ok $Target

$downloaded = 0
$failed = @()

foreach ($file in $Files) {
  $encoded = [uri]::EscapeDataString($file)
  $url = "https://raw.githubusercontent.com/$Repo/$Branch/$encoded"
  $dest = Join-Path $Target $file

  Write-Step "Downloading $file"
  try {
    # Use TLS 1.2 (Windows PowerShell 5.1 defaults to 1.0)
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing -TimeoutSec 30 -ErrorAction Stop
    $size = [math]::Round((Get-Item $dest).Length / 1KB, 1)
    Write-Ok "$file  ($size KB)"
    $downloaded++
  } catch {
    Write-Warn2 "$file  FAILED: $($_.Exception.Message)"
    $failed += $file
  }
}

Write-Host ''

if ($failed.Count -gt 0) {
  Write-Warn2 ("$($failed.Count) file(s) failed to download:")
  $failed | ForEach-Object { Write-Host "      $_" -ForegroundColor DarkGray }
  Write-Host ''
  Write-Host '  Possible reasons:' -ForegroundColor Yellow
  Write-Host '    - No internet / proxy not running' -ForegroundColor DarkGray
  Write-Host '    - GitHub blocked (try with proxy on)' -ForegroundColor DarkGray
  Write-Host '    - Wrong branch name' -ForegroundColor DarkGray
  Write-Host ''
  Write-Host '  Alternative: download the ZIP from Releases instead:' -ForegroundColor Yellow
  Write-Host "    https://github.com/$Repo/releases/latest" -ForegroundColor DarkGray
  Write-Host ''
  exit 1
}

# ---------------------------------------------------------------------------
# Verify
# ---------------------------------------------------------------------------
Write-Step 'Verifying download'

$mainScript = Join-Path $Target 'clash_switch.ps1'
if (-not (Test-Path $mainScript)) {
  Write-Warn2 'clash_switch.ps1 missing'
  exit 1
}

# Syntax check
$parseErrors = $null
[System.Management.Automation.PSParser]::Tokenize(
  (Get-Content $mainScript -Raw -Encoding UTF8), [ref]$parseErrors
) | Out-Null

if ($parseErrors.Count -gt 0) {
  Write-Warn2 "clash_switch.ps1 has $($parseErrors.Count) syntax error(s)"
  exit 1
}
Write-Ok 'clash_switch.ps1 syntax OK'

# Unblock files (downloaded files carry Mark-of-the-Web and may be restricted)
Write-Step 'Unblocking downloaded files'
Get-ChildItem $Target -File | ForEach-Object {
  try {
    Unblock-File -Path $_.FullName -ErrorAction Stop
    Write-Ok $_.Name
  } catch {
    Write-Warn2 "$($_.Name): $($_.Exception.Message)"
  }
}

# ---------------------------------------------------------------------------
# Shortcut (optional)
# ---------------------------------------------------------------------------
if (-not $NoShortcut) {
  Write-Host ''
  Write-Step 'Creating desktop shortcut'

  try {
    $desktop = [Environment]::GetFolderPath('Desktop')
    $lnk = Join-Path $desktop 'Clash Switch.lnk'
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($lnk)
    $shortcut.TargetPath = Join-Path $Target 'start.cmd'
    $shortcut.WorkingDirectory = $Target
    $shortcut.Description = 'Clash DNS leak fix + auto timezone/language'
    # Run the .cmd via cmd.exe so the console window stays
    $shortcut.IconLocation = "$env:SystemRoot\System32\shell32.dll,13"
    $shortcut.Save()
    Write-Ok $lnk
    Write-Host ''
    Write-Host '  Note: to change timezone, right-click the desktop shortcut' -ForegroundColor DarkGray
    Write-Host '        and choose "Run as administrator".' -ForegroundColor DarkGray
  } catch {
    Write-Warn2 "Could not create shortcut: $($_.Exception.Message)"
  }
}

# ---------------------------------------------------------------------------
# Done
# ---------------------------------------------------------------------------
Write-Host ''
Write-Host '==============================================================' -ForegroundColor White
Write-Host '  Installed' -ForegroundColor Green
Write-Host '==============================================================' -ForegroundColor White
Write-Host ''
Write-Host "  Location: $Target" -ForegroundColor Cyan
Write-Host ''
Write-Host '  To run:' -ForegroundColor White
Write-Host "    Right-click start.cmd  ->  Run as administrator" -ForegroundColor DarkGray
Write-Host '    (or use the desktop shortcut)' -ForegroundColor DarkGray
Write-Host ''
Write-Host '  To uninstall:' -ForegroundColor White
Write-Host "    Remove-Item '$Target' -Recurse -Force" -ForegroundColor DarkGray
Write-Host ''

# Offer to launch
Write-Host '  Launch now? (requires admin for timezone) [y/N] ' -NoNewline -ForegroundColor White
$answer = Read-Host
if ($answer -match '^[Yy]') {
  $cmd = Join-Path $Target 'start.cmd'
  Start-Process -FilePath 'cmd.exe' -ArgumentList ('/c start "" "' + $cmd + '"')
}