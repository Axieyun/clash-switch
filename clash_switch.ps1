# Clash Plus 一键切换（全局 TUN / 本地直连）
#
# 分发版：零依赖、自动探测路径，可直接给别人用。
#
# 用法：
#   .\clash_switch.ps1 -Status                 看当前状态
#   .\clash_switch.ps1 -Mode proxy             全局 TUN（DNS + 时区 + 语言全对齐）
#   .\clash_switch.ps1 -Mode local             本地直连（恢复国内 DNS + 北京时区 + 中文）
#
# 可选参数：
#   -NoTimezone      不改系统时区
#   -NoLang          不改浏览器语言
#   -LangHttpOnly    只改 Accept-Language 头，浏览器界面保持中文
#   -Lang ja         手动指定语言
#   -NoRestart       不重启 Clash
#   -ClashExe <路径>  手动指定 Clash 客户端 exe
#
# 需要管理员权限的步骤：改系统时区、改网卡 DNS/IPv6。
# 不带管理员运行时这几步会跳过并提示，其余照常执行。

[CmdletBinding()]
param(
  [ValidateSet('proxy', 'local')]
  [string]$Mode,

  [switch]$Status,
  [switch]$NoTimezone,
  [switch]$NoLang,
  [switch]$LangHttpOnly,
  [string]$Lang,
  [switch]$NoRestart,
  [string]$ClashExe,
  [string]$ManualCountry
)

$ErrorActionPreference = 'Continue'
Set-StrictMode -Version Latest

# ---------------------------------------------------------------------------
# 输出辅助
# ---------------------------------------------------------------------------
function Line { Write-Host ('-' * 66) -ForegroundColor DarkGray }
function Head($text) { Write-Host ''; Write-Host $text -ForegroundColor Cyan }
function Ok($msg) { Write-Host "    [OK] $msg" -ForegroundColor Green }
function Warn($msg) { Write-Host "    [!!] $msg" -ForegroundColor Yellow }
function Bad($msg) { Write-Host "    [XX] $msg" -ForegroundColor Red }
function Dim($msg) { Write-Host "    $msg" -ForegroundColor DarkGray }

# ---------------------------------------------------------------------------
# 路径探测
# ---------------------------------------------------------------------------

# 找 Clash 客户端 exe。支持 MyClash / Clash Verge / Clash for Windows 等。
function Find-ClashExe {
  if ($ClashExe -and (Test-Path $ClashExe)) { return $ClashExe }

  # 1. 从运行中的进程找
  foreach ($name in @('MyClash', 'clash-verge', 'Clash for Windows', 'clash', 'mihomo-party', 'ClashMetaForWindows')) {
    $proc = Get-Process -Name $name -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($proc -and $proc.Path -and (Test-Path $proc.Path)) { return $proc.Path }
  }

  # 2. 常见安装位置
  $candidates = @(
    'D:\Clash\Clash Plus\MyClash.exe',
    "$env:LOCALAPPDATA\Programs\clash-verge\Clash Verge.exe",
    "$env:PROGRAMFILES\Clash Verge\Clash Verge.exe",
    "$env:PROGRAMFILES\Clash for Windows\Clash for Windows.exe",
    "$env:LOCALAPPDATA\Programs\mihomo-party\Mihomo Party.exe"
  )
  foreach ($c in $candidates) {
    if (Test-Path $c) { return $c }
  }

  # 3. 从注册表卸载项找
  $keys = @(
    'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall',
    'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall',
    'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'
  )
  foreach ($k in $keys) {
    Get-ChildItem $k -ErrorAction SilentlyContinue | ForEach-Object {
      $p = Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue
      if ($p.DisplayName -match 'Clash|Mihomo') {
        foreach ($field in @('DisplayIcon', 'InstallLocation')) {
          $v = $p.$field
          if ($v) {
            $path = ($v -replace '"?([^",]+\.exe).*', '$1').Trim('"')
            if ($path -and (Test-Path $path) -and $path -match '\.exe$') { return $path }
          }
        }
      }
    }
  }

  return $null
}

# 找 Clash 配置目录
function Find-ClashConfigDir {
  $candidates = @(
    (Join-Path $env:APPDATA 'Clash Plus\Clash Plus'),
    (Join-Path $env:APPDATA 'clash-verge'),
    (Join-Path $env:APPDATA 'io.github.clash-verge-rev.clash-verge-rev'),
    (Join-Path $env:APPDATA 'mihomo-party'),
    (Join-Path $env:APPDATA 'Clash for Windows'),
    (Join-Path $env:USERPROFILE '.config\clash')
  )
  foreach ($c in $candidates) {
    if (Test-Path $c) { return $c }
  }
  return $null
}

$script:ClashExePath = Find-ClashExe
$script:ConfigDir = Find-ClashConfigDir
$script:SppPath = if ($script:ConfigDir) { Join-Path $script:ConfigDir 'shared_preferences.json' } else { $null }
$script:ProfileDir = if ($script:ConfigDir) { Join-Path $script:ConfigDir 'profiles' } else { $null }

# ---------------------------------------------------------------------------
# DNS 常量
# ---------------------------------------------------------------------------
# 零国内 DNS：全 IP 型 DoT，不需要 bootstrap，运营商无法劫持
$DnsEncrypted = @('tls://1.1.1.1', 'tls://8.8.8.8', 'tls://1.0.0.1', 'tls://8.8.4.4')
# 本地模式：国内 DNS
$DnsDomestic = @('223.5.5.5', '119.29.29.29')
# bootstrap：只解析 DoT 域名，用国内 IP 避免明文被劫持
$DnsBootstrap = @('223.5.5.5', '119.29.29.29')

# ---------------------------------------------------------------------------
# 时区映射（170 条）
# ---------------------------------------------------------------------------
$TzMap = @{
  'Asia/Tokyo' = 'Tokyo Standard Time'
  'Asia/Seoul' = 'Korea Standard Time'
  'Asia/Pyongyang' = 'North Korea Standard Time'
  'Asia/Shanghai' = 'China Standard Time'
  'Asia/Chongqing' = 'China Standard Time'
  'Asia/Harbin' = 'China Standard Time'
  'Asia/Urumqi' = 'Central Asia Standard Time'
  'Asia/Hong_Kong' = 'China Standard Time'
  'Asia/Macau' = 'China Standard Time'
  'Asia/Taipei' = 'Taipei Standard Time'
  'Asia/Singapore' = 'Singapore Standard Time'
  'Asia/Kuala_Lumpur' = 'Singapore Standard Time'
  'Asia/Manila' = 'Singapore Standard Time'
  'Asia/Brunei' = 'Singapore Standard Time'
  'Asia/Jakarta' = 'SE Asia Standard Time'
  'Asia/Pontianak' = 'SE Asia Standard Time'
  'Asia/Bangkok' = 'SE Asia Standard Time'
  'Asia/Ho_Chi_Minh' = 'SE Asia Standard Time'
  'Asia/Saigon' = 'SE Asia Standard Time'
  'Asia/Phnom_Penh' = 'SE Asia Standard Time'
  'Asia/Vientiane' = 'SE Asia Standard Time'
  'Asia/Yangon' = 'Myanmar Standard Time'
  'Asia/Rangoon' = 'Myanmar Standard Time'
  'Asia/Dhaka' = 'Bangladesh Standard Time'
  'Asia/Kathmandu' = 'Nepal Standard Time'
  'Asia/Colombo' = 'Sri Lanka Standard Time'
  'Asia/Kolkata' = 'India Standard Time'
  'Asia/Calcutta' = 'India Standard Time'
  'Asia/Karachi' = 'Pakistan Standard Time'
  'Asia/Tashkent' = 'West Asia Standard Time'
  'Asia/Almaty' = 'Central Asia Standard Time'
  'Asia/Bishkek' = 'Central Asia Standard Time'
  'Asia/Dushanbe' = 'West Asia Standard Time'
  'Asia/Ashgabat' = 'West Asia Standard Time'
  'Asia/Kabul' = 'Afghanistan Standard Time'
  'Asia/Tehran' = 'Iran Standard Time'
  'Asia/Dubai' = 'Arabian Standard Time'
  'Asia/Muscat' = 'Arabian Standard Time'
  'Asia/Riyadh' = 'Arab Standard Time'
  'Asia/Kuwait' = 'Arab Standard Time'
  'Asia/Qatar' = 'Arab Standard Time'
  'Asia/Bahrain' = 'Arab Standard Time'
  'Asia/Baghdad' = 'Arabic Standard Time'
  'Asia/Amman' = 'Jordan Standard Time'
  'Asia/Beirut' = 'Syria Standard Time'
  'Asia/Damascus' = 'Syria Standard Time'
  'Asia/Jerusalem' = 'Israel Standard Time'
  'Asia/Tel_Aviv' = 'Israel Standard Time'
  'Asia/Istanbul' = 'Turkey Standard Time'
  'Europe/Istanbul' = 'Turkey Standard Time'
  'Asia/Tbilisi' = 'Georgian Standard Time'
  'Asia/Yerevan' = 'Caucasus Standard Time'
  'Asia/Baku' = 'Azerbaijan Standard Time'
  'Asia/Yekaterinburg' = 'Ekaterinburg Standard Time'
  'Asia/Omsk' = 'Omsk Standard Time'
  'Asia/Novosibirsk' = 'N. Central Asia Standard Time'
  'Asia/Krasnoyarsk' = 'North Asia Standard Time'
  'Asia/Irkutsk' = 'North Asia East Standard Time'
  'Asia/Yakutsk' = 'Yakutsk Standard Time'
  'Asia/Vladivostok' = 'Vladivostok Standard Time'
  'Asia/Magadan' = 'Magadan Standard Time'
  'Asia/Kamchatka' = 'Russia Time Zone 11'
  'Asia/Ulaanbaatar' = 'Ulaanbaatar Standard Time'
  'Europe/London' = 'GMT Standard Time'
  'Europe/Dublin' = 'GMT Standard Time'
  'Europe/Lisbon' = 'GMT Standard Time'
  'Atlantic/Canary' = 'GMT Standard Time'
  'Europe/Paris' = 'Romance Standard Time'
  'Europe/Madrid' = 'Romance Standard Time'
  'Europe/Barcelona' = 'Romance Standard Time'
  'Europe/Brussels' = 'Romance Standard Time'
  'Europe/Monaco' = 'Romance Standard Time'
  'Europe/Amsterdam' = 'W. Europe Standard Time'
  'Europe/Berlin' = 'W. Europe Standard Time'
  'Europe/Zurich' = 'W. Europe Standard Time'
  'Europe/Vienna' = 'W. Europe Standard Time'
  'Europe/Rome' = 'W. Europe Standard Time'
  'Europe/Luxembourg' = 'W. Europe Standard Time'
  'Europe/Oslo' = 'W. Europe Standard Time'
  'Europe/Stockholm' = 'W. Europe Standard Time'
  'Europe/Copenhagen' = 'W. Europe Standard Time'
  'Europe/Prague' = 'Central Europe Standard Time'
  'Europe/Budapest' = 'Central Europe Standard Time'
  'Europe/Belgrade' = 'Central Europe Standard Time'
  'Europe/Bratislava' = 'Central Europe Standard Time'
  'Europe/Ljubljana' = 'Central Europe Standard Time'
  'Europe/Warsaw' = 'Central European Standard Time'
  'Europe/Zagreb' = 'Central European Standard Time'
  'Europe/Sarajevo' = 'Central European Standard Time'
  'Europe/Skopje' = 'Central European Standard Time'
  'Europe/Podgorica' = 'Central European Standard Time'
  'Europe/Tirane' = 'Central European Standard Time'
  'Europe/Athens' = 'GTB Standard Time'
  'Europe/Bucharest' = 'GTB Standard Time'
  'Europe/Sofia' = 'FLE Standard Time'
  'Europe/Helsinki' = 'FLE Standard Time'
  'Europe/Kiev' = 'FLE Standard Time'
  'Europe/Kyiv' = 'FLE Standard Time'
  'Europe/Riga' = 'FLE Standard Time'
  'Europe/Tallinn' = 'FLE Standard Time'
  'Europe/Vilnius' = 'FLE Standard Time'
  'Europe/Chisinau' = 'E. Europe Standard Time'
  'Europe/Minsk' = 'Belarus Standard Time'
  'Europe/Moscow' = 'Russian Standard Time'
  'Europe/Simferopol' = 'Russian Standard Time'
  'Europe/Volgograd' = 'Volgograd Standard Time'
  'Europe/Samara' = 'Russia Time Zone 3'
  'Europe/Malta' = 'W. Europe Standard Time'
  'Europe/Reykjavik' = 'Greenwich Standard Time'
  'Atlantic/Reykjavik' = 'Greenwich Standard Time'
  'America/New_York' = 'Eastern Standard Time'
  'America/Toronto' = 'Eastern Standard Time'
  'America/Detroit' = 'Eastern Standard Time'
  'America/Montreal' = 'Eastern Standard Time'
  'America/Chicago' = 'Central Standard Time'
  'America/Winnipeg' = 'Central Standard Time'
  'America/Mexico_City' = 'Central Standard Time (Mexico)'
  'America/Denver' = 'Mountain Standard Time'
  'America/Edmonton' = 'Mountain Standard Time'
  'America/Phoenix' = 'US Mountain Standard Time'
  'America/Los_Angeles' = 'Pacific Standard Time'
  'America/Vancouver' = 'Pacific Standard Time'
  'America/Tijuana' = 'Pacific Standard Time (Mexico)'
  'America/Anchorage' = 'Alaskan Standard Time'
  'Pacific/Honolulu' = 'Hawaiian Standard Time'
  'America/Halifax' = 'Atlantic Standard Time'
  'America/St_Johns' = 'Newfoundland Standard Time'
  'America/Sao_Paulo' = 'E. South America Standard Time'
  'America/Rio_de_Janeiro' = 'E. South America Standard Time'
  'America/Buenos_Aires' = 'Argentina Standard Time'
  'America/Argentina/Buenos_Aires' = 'Argentina Standard Time'
  'America/Santiago' = 'Pacific SA Standard Time'
  'America/Lima' = 'SA Pacific Standard Time'
  'America/Bogota' = 'SA Pacific Standard Time'
  'America/Caracas' = 'Venezuela Standard Time'
  'America/La_Paz' = 'SA Western Standard Time'
  'America/Montevideo' = 'Montevideo Standard Time'
  'America/Asuncion' = 'Paraguay Standard Time'
  'America/Panama' = 'SA Pacific Standard Time'
  'America/Costa_Rica' = 'Central America Standard Time'
  'America/Guatemala' = 'Central America Standard Time'
  'America/Havana' = 'Cuba Standard Time'
  'America/Santo_Domingo' = 'SA Western Standard Time'
  'America/Puerto_Rico' = 'SA Western Standard Time'
  'Australia/Sydney' = 'AUS Eastern Standard Time'
  'Australia/Melbourne' = 'AUS Eastern Standard Time'
  'Australia/Canberra' = 'AUS Eastern Standard Time'
  'Australia/Hobart' = 'Tasmania Standard Time'
  'Australia/Brisbane' = 'E. Australia Standard Time'
  'Australia/Adelaide' = 'Cen. Australia Standard Time'
  'Australia/Darwin' = 'AUS Central Standard Time'
  'Australia/Perth' = 'W. Australia Standard Time'
  'Pacific/Auckland' = 'New Zealand Standard Time'
  'Pacific/Fiji' = 'Fiji Standard Time'
  'Pacific/Guam' = 'West Pacific Standard Time'
  'Pacific/Port_Moresby' = 'West Pacific Standard Time'
  'Pacific/Noumea' = 'Central Pacific Standard Time'
  'Pacific/Tongatapu' = 'Tonga Standard Time'
  'Pacific/Apia' = 'Samoa Standard Time'
  'Africa/Cairo' = 'Egypt Standard Time'
  'Africa/Johannesburg' = 'South Africa Standard Time'
  'Africa/Lagos' = 'W. Central Africa Standard Time'
  'Africa/Nairobi' = 'E. Africa Standard Time'
  'Africa/Casablanca' = 'Morocco Standard Time'
  'Africa/Accra' = 'Greenwich Standard Time'
  'Africa/Algiers' = 'W. Central Africa Standard Time'
  'Africa/Tunis' = 'W. Central Africa Standard Time'
  'UTC' = 'UTC'
  'Etc/UTC' = 'UTC'
  'Etc/GMT' = 'UTC'
}

# ---------------------------------------------------------------------------
# 语言映射（143 条）
# ---------------------------------------------------------------------------
$CountryLang = @{
  'JP' = 'ja'; 'KR' = 'ko'; 'KP' = 'ko'; 'CN' = 'zh-CN'
  'HK' = 'zh-HK'; 'MO' = 'zh-MO'; 'TW' = 'zh-TW'; 'MN' = 'mn'
  'SG' = 'en-SG'; 'MY' = 'ms'; 'TH' = 'th'; 'VN' = 'vi'
  'ID' = 'id'; 'PH' = 'en-PH'; 'BN' = 'ms'; 'KH' = 'km'
  'LA' = 'lo'; 'MM' = 'my'
  'IN' = 'en-IN'; 'PK' = 'ur'; 'BD' = 'bn'; 'LK' = 'si'
  'NP' = 'ne'; 'BT' = 'dz'; 'MV' = 'dv'; 'AF' = 'fa'
  'KZ' = 'kk'; 'UZ' = 'uz'; 'KG' = 'ky'; 'TJ' = 'tg'; 'TM' = 'tk'
  'AE' = 'ar'; 'SA' = 'ar'; 'QA' = 'ar'; 'KW' = 'ar'; 'BH' = 'ar'
  'OM' = 'ar'; 'IQ' = 'ar'; 'JO' = 'ar'; 'LB' = 'ar'; 'SY' = 'ar'
  'YE' = 'ar'; 'PS' = 'ar'; 'IL' = 'he'; 'TR' = 'tr'; 'IR' = 'fa'
  'GE' = 'ka'; 'AM' = 'hy'; 'AZ' = 'az'
  'GB' = 'en-GB'; 'IE' = 'en-IE'; 'FR' = 'fr'; 'DE' = 'de'; 'AT' = 'de'
  'CH' = 'de'; 'LI' = 'de'; 'NL' = 'nl'; 'BE' = 'nl'; 'LU' = 'lb'
  'ES' = 'es'; 'PT' = 'pt'; 'IT' = 'it'; 'MT' = 'mt'; 'GR' = 'el'
  'CY' = 'el'; 'SE' = 'sv'; 'NO' = 'nb'; 'DK' = 'da'; 'FI' = 'fi'
  'IS' = 'is'; 'PL' = 'pl'; 'CZ' = 'cs'; 'SK' = 'sk'; 'HU' = 'hu'
  'RO' = 'ro'; 'BG' = 'bg'; 'HR' = 'hr'; 'SI' = 'sl'; 'RS' = 'sr'
  'BA' = 'bs'; 'ME' = 'sr'; 'MK' = 'mk'; 'AL' = 'sq'; 'RU' = 'ru'
  'UA' = 'uk'; 'BY' = 'be'; 'MD' = 'ro'; 'LT' = 'lt'; 'LV' = 'lv'
  'EE' = 'et'
  'US' = 'en-US'; 'CA' = 'en-CA'; 'MX' = 'es-MX'
  'GT' = 'es'; 'CR' = 'es'; 'PA' = 'es'; 'CU' = 'es'; 'DO' = 'es'
  'PR' = 'es'; 'HN' = 'es'; 'SV' = 'es'; 'NI' = 'es'; 'BZ' = 'en'
  'JM' = 'en'; 'TT' = 'en'; 'HT' = 'fr'
  'BR' = 'pt-BR'; 'AR' = 'es-AR'; 'CL' = 'es-CL'; 'CO' = 'es-CO'; 'PE' = 'es-PE'
  'VE' = 'es-VE'; 'EC' = 'es'; 'BO' = 'es'; 'PY' = 'es'; 'UY' = 'es'
  'GY' = 'en'; 'SR' = 'nl'
  'AU' = 'en-AU'; 'NZ' = 'en-NZ'; 'FJ' = 'en-FJ'; 'PG' = 'en-PG'
  'GU' = 'en-GU'; 'NC' = 'fr'; 'WS' = 'sm'; 'TO' = 'to'
  'ZA' = 'en-ZA'; 'EG' = 'ar'; 'NG' = 'en-NG'; 'KE' = 'sw'; 'ET' = 'am'
  'GH' = 'en-GH'; 'TZ' = 'sw'; 'UG' = 'sw'; 'MA' = 'ar'; 'DZ' = 'ar'
  'TN' = 'ar'; 'LY' = 'ar'; 'SN' = 'fr'; 'CI' = 'fr'; 'CM' = 'fr'
  'MU' = 'en'; 'MG' = 'mg'
}

# ---------------------------------------------------------------------------
# 联网查询
# ---------------------------------------------------------------------------
function Test-Elevated {
  $id = [Security.Principal.WindowsIdentity]::GetCurrent()
  $pr = New-Object Security.Principal.WindowsPrincipal($id)
  return $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# 用稳健的方式替换 Get-ExitInfo
# 关键改进：
#   1. 增加 5 个 IP 源 + 5 个地理源（避免单一源限流）
#   2. 用属性存在性检查代替直接访问（StrictMode 安全）
#   3. 失败时返回详细原因，而不是笼统的"取不到"
#   4. 支持手动指定（-ManualIp / -ManualCountry）

function Get-PropSafe {
  param($Obj, [string]$Name)
  if ($null -eq $Obj) { return $null }
  try {
    $p = $Obj.PSObject.Properties[$Name]
    if ($p) { return $p.Value }
  } catch { }
  return $null
}

function Get-ExitInfo {
  param(
    [string]$ManualIp,
    [string]$ManualCountry
  )

  $ip = $ManualIp
  $ipErrors = @()

  # ---- 1. 取出口 IP ----
  if (-not $ip) {
    $ipSources = @(
      @{ Name = 'ipify';      Url = 'https://api.ipify.org' },
      @{ Name = 'ifconfig.me'; Url = 'https://ifconfig.me/ip' },
      @{ Name = 'icanhazip';  Url = 'https://icanhazip.com' },
      @{ Name = 'ip.sb';      Url = 'https://api.ip.sb/ip' },
      @{ Name = 'ipinfo';     Url = 'https://ipinfo.io/ip' },
      @{ Name = 'cloudflare'; Url = 'https://1.1.1.1/cdn-cgi/trace' },
      @{ Name = 'aws';        Url = 'https://checkip.amazonaws.com' }
    )
    foreach ($src in $ipSources) {
      try {
        $raw = (Invoke-WebRequest $src.Url -TimeoutSec 6 -UseBasicParsing -ErrorAction Stop).Content.Trim()
        if ($src.Name -eq 'cloudflare') {
          $m = [regex]::Match($raw, '(?m)^ip=(\d+\.\d+\.\d+\.\d+)$')
          if ($m.Success) { $raw = $m.Groups[1].Value }
        }
        if ($raw -match '^\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}$') {
          $ip = $raw
          break
        }
        $ipErrors += ($src.Name + ': 格式不符')
      } catch {
        $ipErrors += ($src.Name + ': ' + $_.Exception.Message.Substring(0, [Math]::Min(40, $_.Exception.Message.Length)))
      }
    }
  }

  if (-not $ip) {
    return @{
      Ok = $false
      Reason = '取不到出口 IP'
      Detail = ($ipErrors -join ' | ')
      Hint = '代理没开？或者所有 IP 源都被墙了。试试 -ManualIp 手动指定'
    }
  }

  # ---- 2. 查地理位置 ----
  if ($ManualCountry) {
    # 手动指定了国家，时区从国家推断
    return @{
      Ok = $true
      Ip = $ip
      Country = $ManualCountry
      City = '?'
      Timezone = $null
      Source = 'manual'
    }
  }

  $geoSources = @(
    @{ Name = 'ipwho.is';   Url = "https://ipwho.is/$ip" },
    @{ Name = 'freeipapi';  Url = "https://freeipapi.com/api/json/$ip" },
    @{ Name = 'ipapi.co';   Url = "https://ipapi.co/$ip/json/" },
    @{ Name = 'ip-api';     Url = "http://ip-api.com/json/${ip}?fields=status,country,countryCode,city,timezone" },
    @{ Name = 'ipinfo.io';  Url = "https://ipinfo.io/$ip/json" },
    @{ Name = 'geojs';      Url = "https://get.geojs.io/v1/ip/geo/$ip.json" }
  )
  $geoErrors = @()

  foreach ($src in $geoSources) {
    try {
      $r = Invoke-RestMethod $src.Url -TimeoutSec 6 -ErrorAction Stop

      # 时区：兼容 string / object.id / timeZone 三种格式
      $tz = $null
      $rawTz = Get-PropSafe $r 'timezone'
      if ($rawTz -is [string]) { $tz = $rawTz }
      elseif ($null -ne $rawTz) {
        $tzId = Get-PropSafe $rawTz 'id'
        if ($tzId) { $tz = $tzId }
      }
      if (-not $tz) {
        $alt = Get-PropSafe $r 'timeZone'
        if ($alt -is [string]) { $tz = $alt }
      }

      # 国家代码
      $cc = Get-PropSafe $r 'country_code'
      if (-not $cc) { $cc = Get-PropSafe $r 'countryCode' }
      if (-not $cc) { $cc = Get-PropSafe $r 'country_iso' }
      if (-not $cc) {
        $countryName = Get-PropSafe $r 'country'
        if ($countryName -is [string] -and $countryName.Length -eq 2) { $cc = $countryName }
      }

      # 城市
      $city = Get-PropSafe $r 'city'
      if (-not $city) { $city = Get-PropSafe $r 'region' }
      if (-not $city) { $city = Get-PropSafe $r 'region_name' }

      # status 检查（ip-api 用 status=success/fail）
      $status = Get-PropSafe $r 'status'
      if ($status -and $status -ne 'success') {
        $geoErrors += ($src.Name + ': status=' + $status)
        continue
      }

      if ($tz -or $cc) {
        return @{
          Ok = $true
          Ip = $ip
          Timezone = $tz
          Country = $cc
          City = $(if ($city) { $city } else { '?' })
          Source = $src.Name
        }
      }
      $geoErrors += ($src.Name + ': 无可用字段')
    } catch {
      $msg = $_.Exception.Message
      if ($msg -match '429') {
        $geoErrors += ($src.Name + ': 429 限流')
      } else {
        $geoErrors += ($src.Name + ': ' + $msg.Substring(0, [Math]::Min(40, $msg.Length)))
      }
    }
  }

  return @{
    Ok = $false
    Ip = $ip
    Reason = '取到 IP 但查不到地理位置'
    Detail = ($geoErrors -join ' | ')
    Hint = '用 -ManualCountry JP 手动指定国家代码'
  }
}


function Set-SystemTimezone($iana) {
  if (-not $iana) { Warn '没有时区信息，跳过'; return $false }

  $windowsId = $null
  if ($TzMap.ContainsKey($iana)) { $windowsId = $TzMap[$iana] }

  # 兜底：.NET 直接识别 IANA（.NET 6+ / Win11）
  if (-not $windowsId) {
    try { $windowsId = ([TimeZoneInfo]::FindSystemTimeZoneById($iana)).Id } catch { }
  }

  if (-not $windowsId) {
    Warn ("时区 '$iana' 无法映射到 Windows 时区")
    Dim '用 -NoTimezone 跳过，或到 Windows 设置里手动改'
    return $false
  }

  if ((Get-TimeZone).Id -eq $windowsId) {
    Dim "系统时区已是 $windowsId，无需修改"
    return $true
  }

  if (-not (Test-Elevated)) {
    Warn "改时区需要管理员权限（$(Get-TimeZone).Id -> $windowsId）"
    Dim '以管理员身份运行本脚本，或用 Windows 设置手动改'
    return $false
  }

  try {
    Set-TimeZone -Id $windowsId -ErrorAction Stop
    Ok "时区 -> $windowsId  [$iana]"
    return $true
  } catch {
    Bad ('改时区失败: ' + $_.Exception.Message)
    return $false
  }
}

# ---------------------------------------------------------------------------
# 浏览器语言（纯 PowerShell，无 Python 依赖）
# ---------------------------------------------------------------------------
function Get-BrowserPaths {
  $local = $env:LOCALAPPDATA
  foreach ($b in @(
    @{ name = 'Chrome'; dir = (Join-Path $local 'Google\Chrome\User Data') },
    @{ name = 'Edge'; dir = (Join-Path $local 'Microsoft\Edge\User Data') }
  )) {
    $pref = Join-Path $b.dir 'Default\Preferences'
    $state = Join-Path $b.dir 'Local State'
    if ((Test-Path $pref) -or (Test-Path $state)) {
      return @{ Name = $b.name; Pref = $pref; State = $state }
    }
  }
  return $null
}

# 从 JSON 文本里读字符串字段（不解析整个文件，避免 234 KB 往返风险）
function Get-JsonStr {
  param([string]$Json, [string]$Name)
  if (-not $Json) { return $null }
  $m = [regex]::Match($Json, '"' + [regex]::Escape($Name) + '"\s*:\s*"((?:[^"\\]|\\.)*)"')
  if (-not $m.Success) { return $null }
  return [regex]::Unescape($m.Groups[1].Value)
}

# 设置字符串字段：存在则替换，不存在则插入到容器对象开头
function Set-JsonStr {
  param([string]$Json, [string]$Name, [string]$Value, [string]$Container)
  $fieldRe = '"' + [regex]::Escape($Name) + '"\s*:\s*"(?:[^"\\]|\\.)*"'
  $newField = '"' + $Name + '":"' + ($Value -replace '\\', '\\' -replace '"', '\"') + '"'

  if ([regex]::IsMatch($Json, $fieldRe)) {
    return [regex]::Replace($Json, $fieldRe, $newField, 1)
  }

  $containerRe = '"' + [regex]::Escape($Container) + '"\s*:\s*\{'
  $m = [regex]::Match($Json, $containerRe)
  if (-not $m.Success) {
    $idx = $Json.LastIndexOf('}')
    if ($idx -lt 0) { return $Json }
    return $Json.Substring(0, $idx) + ',"' + $Container + '":{' + $newField + '}' + $Json.Substring($idx)
  }

  $at = $m.Index + $m.Length
  $rest = $Json.Substring($at).TrimStart()
  $sep = if ($rest.StartsWith('}')) { '' } else { ',' }
  return $Json.Substring(0, $at) + $newField + $sep + $Json.Substring($at)
}

# 移除字符串字段
function Remove-JsonStr {
  param([string]$Json, [string]$Name)
  $fieldRe = '"' + [regex]::Escape($Name) + '"\s*:\s*"(?:[^"\\]|\\.)*"'
  if (-not [regex]::IsMatch($Json, $fieldRe)) { return $Json }

  # 优先删掉「字段,」；否则删掉「,字段」
  $after = [regex]::Replace($Json, '(' + $fieldRe + '\s*,\s*)', '', 1)
  if ($after -ne $Json) { return $after }
  $after = [regex]::Replace($Json, '(,\s*' + $fieldRe + ')', '', 1)
  if ($after -ne $Json) { return $after }
  # 只剩这一个字段：置空串而不是留下非法 JSON
  return [regex]::Replace($Json, $fieldRe, '"' + $Name + '":""', 1)
}

function Read-TextFile([string]$Path) {
  if (-not (Test-Path $Path)) { return $null }
  return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

function Write-TextFile([string]$Path, [string]$Text) {
  $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
  [System.IO.File]::WriteAllText($Path, $Text, $utf8NoBom)
}

function Get-BrowserLang {
  param($Paths)
  $result = @{ Accept = $null; Selected = $null; AppLocale = $null }
  if (-not $Paths) { return $result }
  $pref = Read-TextFile $Paths.Pref
  if ($pref) {
    $result.Accept = Get-JsonStr $pref 'accept_languages'
    $result.Selected = Get-JsonStr $pref 'selected_languages'
  }
  $state = Read-TextFile $Paths.State
  if ($state) { $result.AppLocale = Get-JsonStr $state 'app_locale' }
  return $result
}

function Stop-Browsers {
  $procs = Get-Process -Name 'chrome', 'msedge' -ErrorAction SilentlyContinue
  if (-not $procs) { return $true }
  Dim ("关闭浏览器（" + $procs.Count + " 个进程）…")
  $procs | Stop-Process -Force -ErrorAction SilentlyContinue
  for ($i = 0; $i -lt 10; $i++) {
    Start-Sleep -Seconds 1
    if (-not (Get-Process -Name 'chrome', 'msedge' -ErrorAction SilentlyContinue)) { return $true }
  }
  return $false
}

function Set-BrowserLang($lang, $httpOnly) {
  $paths = Get-BrowserPaths
  if (-not $paths) { Warn '没找到 Chrome / Edge 配置，跳过'; return $false }

  if (-not (Stop-Browsers)) {
    Bad '浏览器没能完全关闭，改了会被覆盖'
    Dim '请手动退出浏览器（含托盘）后重跑'
    return $false
  }

  # accept_languages 只写纯语言代码，浏览器自己算 q 值
  $accept = if ($lang -match '-') { "$lang,en" } else { "$lang,en-US,en" }
  if ($lang -eq 'en-US') { $accept = 'en-US,en' }
  if ($lang -eq 'en') { $accept = 'en' }

  # Preferences
  $pref = Read-TextFile $paths.Pref
  if ($pref) {
    Copy-Item $paths.Pref ($paths.Pref + '.bak') -Force -ErrorAction SilentlyContinue
    $pref = Set-JsonStr $pref 'accept_languages' $accept 'intl'
    $pref = Set-JsonStr $pref 'selected_languages' $accept 'intl'
    Write-TextFile $paths.Pref $pref
  }

  # Local State
  $state = Read-TextFile $paths.State
  if ($state) {
    if ($httpOnly) {
      $state = Remove-JsonStr $state 'app_locale'
      Dim '界面语言保持不变（只改 HTTP 头）'
    } else {
      $state = Set-JsonStr $state 'app_locale' $lang 'intl'
      Dim "界面语言 -> $lang"
    }
    Write-TextFile $paths.State $state
  }

  # 校验
  $check = Get-BrowserLang $paths
  if ($check.Accept -ne $accept) {
    Warn ('配置校验失败：期望 "' + $accept + '"，实际 "' + $check.Accept + '"')
    return $false
  }
  return $true
}

function Clear-BrowserLang {
  $paths = Get-BrowserPaths
  if (-not $paths) { return }

  if (-not (Stop-Browsers)) {
    Bad '浏览器没能完全关闭'
    return
  }

  $pref = Read-TextFile $paths.Pref
  if ($pref) {
    $pref = Remove-JsonStr $pref 'accept_languages'
    $pref = Remove-JsonStr $pref 'selected_languages'
    Write-TextFile $paths.Pref $pref
  }

  $state = Read-TextFile $paths.State
  if ($state) {
    $state = Remove-JsonStr $state 'app_locale'
    Write-TextFile $paths.State $state
  }
}

# ---------------------------------------------------------------------------
# Clash 配置读写
# ---------------------------------------------------------------------------
function Read-ClashConfig {
  if (-not $script:SppPath -or -not (Test-Path $script:SppPath)) { return $null }
  try {
    $doc = Get-Content $script:SppPath -Raw -Encoding UTF8 | ConvertFrom-Json
    return @{
      Raw = $doc
      Config = ($doc.'flutter.config' | ConvertFrom-Json)
    }
  } catch {
    return $null
  }
}

function Save-ClashConfig($doc) {
  $doc.Raw.'flutter.config' = ($doc.Config | ConvertTo-Json -Depth 30 -Compress)
  $json = $doc.Raw | ConvertTo-Json -Depth 30
  Copy-Item $script:SppPath ($script:SppPath + '.bak-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) -Force -ErrorAction SilentlyContinue
  Write-TextFile $script:SppPath $json
}

function Set-ClashTun($mode) {
  $doc = Read-ClashConfig
  if (-not $doc) { Warn '读不到 Clash 配置，跳过 DNS/TUN 设置'; return $false }

  $cc = $doc.Config.patchClashConfig
  if (-not $cc) { Warn '配置里没有 patchClashConfig 段，跳过'; return $false }

  if (-not $cc.dns) { $cc | Add-Member -NotePropertyName dns -NotePropertyValue ([pscustomobject]@{}) -Force }
  if (-not $cc.tun) { $cc | Add-Member -NotePropertyName tun -NotePropertyValue ([pscustomobject]@{}) -Force }

  if ($mode -eq 'proxy') {
    $cc.tun | Add-Member -NotePropertyName enable -NotePropertyValue $true -Force
    $cc.tun | Add-Member -NotePropertyName stack -NotePropertyValue 'gvisor' -Force
    $cc.tun | Add-Member -NotePropertyName 'auto-route' -NotePropertyValue $true -Force
    $cc.dns | Add-Member -NotePropertyName nameserver -NotePropertyValue $DnsEncrypted -Force
    $cc.dns | Add-Member -NotePropertyName 'proxy-server-nameserver' -NotePropertyValue $DnsEncrypted[0..1] -Force
    $cc.dns | Add-Member -NotePropertyName fallback -NotePropertyValue @() -Force
    $cc.dns | Add-Member -NotePropertyName 'default-nameserver' -NotePropertyValue $DnsBootstrap -Force
    $cc.dns | Add-Member -NotePropertyName 'nameserver-policy' -NotePropertyValue ([pscustomobject]@{ '+.internal.crop.com' = '10.0.0.1' }) -Force
    $cc.dns | Add-Member -NotePropertyName 'fallback-filter' -NotePropertyValue ([pscustomobject]@{ ipcidr = @('240.0.0.0/4', '0.0.0.0/32') }) -Force
    $cc.dns | Add-Member -NotePropertyName 'respect-rules' -NotePropertyValue $true -Force
    $cc.dns | Add-Member -NotePropertyName ipv6 -NotePropertyValue $false -Force
  } else {
    $cc.tun | Add-Member -NotePropertyName enable -NotePropertyValue $false -Force
    $cc.dns | Add-Member -NotePropertyName nameserver -NotePropertyValue $DnsDomestic -Force
    $cc.dns | Add-Member -NotePropertyName 'proxy-server-nameserver' -NotePropertyValue $DnsDomestic -Force
    $cc.dns | Add-Member -NotePropertyName fallback -NotePropertyValue @() -Force
    $cc.dns | Add-Member -NotePropertyName 'default-nameserver' -NotePropertyValue $DnsBootstrap -Force
    $cc.dns.PSObject.Properties.Remove('nameserver-policy')
    $cc.dns | Add-Member -NotePropertyName 'fallback-filter' -NotePropertyValue ([pscustomobject]@{ geoip = $true; 'geoip-code' = 'CN'; ipcidr = @('240.0.0.0/4') }) -Force
    $cc.dns | Add-Member -NotePropertyName ipv6 -NotePropertyValue $false -Force
  }

  Save-ClashConfig $doc
  Ok ("Clash 配置 -> " + $mode)
  return $true
}

function Set-SystemNetwork($mode) {
  if (-not (Test-Elevated)) {
    Warn '改网卡 DNS / IPv6 需要管理员权限，跳过'
    return
  }

  # 找主网卡（有默认路由的那个）
  $ifIndex = (Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
    Sort-Object RouteMetric | Select-Object -First 1).ifIndex
  if (-not $ifIndex) { Warn '找不到默认路由网卡，跳过'; return }

  $adapter = Get-NetAdapter -InterfaceIndex $ifIndex -ErrorAction SilentlyContinue
  if (-not $adapter) { Warn '找不到网卡，跳过'; return }
  $name = $adapter.Name

  if ($mode -eq 'proxy') {
    # 指向 1.1.1.1：发往它的 53 端口流量会走 TUN，被 dns-hijack 劫持
    # 不能填 127.0.0.1 —— 回环不走 TUN，会被 ICS 接住
    try {
      Set-DnsClientServerAddress -InterfaceAlias $name -ServerAddresses @('1.1.1.1', '8.8.8.8') -ErrorAction Stop
      Ok "$name DNS -> 1.1.1.1, 8.8.8.8"
    } catch { Warn ("设置 DNS 失败: " + $_.Exception.Message) }

    try {
      Disable-NetAdapterBinding -Name $name -ComponentID 'ms_tcpip6' -ErrorAction Stop
      Ok "$name IPv6 已关闭"
    } catch { Warn ("关闭 IPv6 失败: " + $_.Exception.Message) }
  } else {
    try {
      Set-DnsClientServerAddress -InterfaceAlias $name -ServerAddresses $DnsDomestic -ErrorAction Stop
      Ok ("$name DNS -> " + ($DnsDomestic -join ', '))
    } catch { Warn ("设置 DNS 失败: " + $_.Exception.Message) }

    try {
      Enable-NetAdapterBinding -Name $name -ComponentID 'ms_tcpip6' -ErrorAction Stop
      Ok "$name IPv6 已恢复"
    } catch { Warn ("恢复 IPv6 失败: " + $_.Exception.Message) }
  }

  ipconfig /flushdns 2>&1 | Out-Null
  Ok 'DNS 缓存已刷新'
}

function Restart-Clash($mode) {
  if (-not $script:ClashExePath) { Warn '找不到 Clash 程序，跳过重启'; return }

  Get-Process -Name 'MyClash', 'MyClashCore', 'clash-verge', 'Clash for Windows' -ErrorAction SilentlyContinue |
    Stop-Process -Force -ErrorAction SilentlyContinue
  Start-Sleep -Seconds 3

  # 用 explorer 代启：管理员权限下 Start-Process 启动的程序会随脚本退出而被杀
  Start-Process -FilePath 'explorer.exe' -ArgumentList ('"' + $script:ClashExePath + '"')
  Dim '正在启动 Clash…'
  Start-Sleep -Seconds 14

  $core = Get-Process -Name 'MyClashCore', 'clash-verge', 'Clash for Windows', 'mihomo' -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($core) { Ok ('Clash 已启动 (PID ' + $core.Id + ')') } else { Warn 'Clash 可能没启动，请手动打开' }

  if ($mode -eq 'proxy') {
    Dim '等待 TUN 恢复…'
    $up = $false
    for ($i = 0; $i -lt 10; $i++) {
      Start-Sleep -Seconds 2
      if (Get-NetAdapter -Name 'Clash Plus' -ErrorAction SilentlyContinue) { $up = $true; break }
      # 其他客户端的 TUN 网卡名
      if (Get-NetAdapter -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'Clash|Mihomo|Meta|TUN' }) { $up = $true; break }
    }
    if ($up) { Ok 'TUN 已恢复' }
    else {
      Warn 'TUN 未自动开启 —— 请到 Clash 界面手动打开「TUN 模式」'
      Dim '多数客户端重启后不恢复 TUN，这是它们的行为'
    }
  }
}

# ---------------------------------------------------------------------------
# 状态显示
# ---------------------------------------------------------------------------
function Show-Status {
  Head '当前状态'
  Line

  # Clash 程序
  Write-Host ('  Clash 程序:  ' + $(if ($script:ClashExePath) { $script:ClashExePath } else { '(未找到)' }))

  # 配置
  $doc = Read-ClashConfig
  if ($doc) {
    $cc = $doc.Config.patchClashConfig
    $ns = @($cc.dns.nameserver)
    $domestic = ($ns -join ' ') -match '223\.5\.5\.5|119\.29\.29\.29|doh\.pub|alidns'

    Write-Host ('  DNS:         ' + $(if ($domestic) { '国内 (' + ($ns -join ', ') + ')' } else { '加密 IP 型 (' + ($ns -join ', ') + ')' }))
    Write-Host ('  auto-route:  ' + $(if ($cc.tun.'auto-route') { '开启' } else { '关闭' }))
    Write-Host ('  stack:       ' + $cc.tun.stack)
  } else {
    Write-Host '  DNS:         (读不到配置)' -ForegroundColor DarkGray
  }

  # TUN
  $tun = Get-NetAdapter -ErrorAction SilentlyContinue |
    Where-Object { $_.InterfaceDescription -match 'Wintun|TAP|Meta' -or $_.Name -match 'Clash|Mihomo|Meta' } |
    Select-Object -First 1
  Write-Host ('  TUN:         ' + $(if ($tun) { '开启 (' + $tun.Name + ' / ' + $tun.Status + ')' } else { '关闭' }))

  # 系统时区
  $tz = Get-TimeZone
  Write-Host ('  系统时区:    ' + $tz.Id + '  ' + $tz.BaseUtcOffset)

  # 浏览器语言
  $bp = Get-BrowserPaths
  if ($bp) {
    $bl = Get-BrowserLang $bp
    Write-Host ('  浏览器语言:  ' + $(if ($bl.Accept) { $bl.Accept } else { '(跟随系统)' }) +
      '   app_locale=' + $(if ($bl.AppLocale) { $bl.AppLocale } else { '(跟随系统)' }))
  } else {
    Write-Host '  浏览器语言:  (没找到 Chrome/Edge)' -ForegroundColor DarkGray
  }

  # 出口
  $exit = Get-ExitInfo
  if ($exit.Ok) {
    Write-Host ('  出口 IP:     ' + $exit.Ip + '  ' + $exit.Country + ' ' + $exit.City + '  ' + $exit.Timezone) -ForegroundColor Green
  } else {
    Write-Host ('  出口 IP:     取不到 (' + $exit.Reason + ')') -ForegroundColor DarkGray
  }

  Write-Host ''
}

# ---------------------------------------------------------------------------
# 主流程
# ---------------------------------------------------------------------------
Write-Host ''
Write-Host '==============================================================' -ForegroundColor White
Write-Host '  Clash 模式切换（全局 TUN / 本地直连）' -ForegroundColor White
Write-Host '==============================================================' -ForegroundColor White

Write-Host ''
Write-Host ('  Clash 程序: ' + $(if ($script:ClashExePath) { $script:ClashExePath } else { '未找到（用 -ClashExe 指定）' })) -ForegroundColor DarkGray
Write-Host ('  配置目录:   ' + $(if ($script:ConfigDir) { $script:ConfigDir } else { '未找到' })) -ForegroundColor DarkGray
Write-Host ('  管理员权限: ' + $(if (Test-Elevated) { '有' } else { '无（时区/网卡设置会跳过）' })) -ForegroundColor DarkGray

if ($Status -or -not $Mode) {
  Show-Status
  if (-not $Mode) { exit 0 }
}

$label = if ($Mode -eq 'proxy') { 'proxy（全局 TUN + 零国内 DNS + 自动时区/语言）' } else { 'local（本地直连 + 国内 DNS + 北京时区/中文）' }
Head "切换到 $label"
Line

# 1. 探测出口
Write-Host '  [1/5] 探测代理出口'
$exitInfo = $null
$needExit = ($Mode -eq 'proxy') -and (-not $NoTimezone -or -not $NoLang)
$needExit = ($Mode -eq 'proxy') -and (-not $NoTimezone -or -not $NoLang)
if ($needExit) {
  $clashAlive = Get-Process -Name 'MyClashCore', 'clash-verge', 'Clash for Windows', 'mihomo' -ErrorAction SilentlyContinue
  if (-not $clashAlive) {
    Warn 'Clash 没在运行'
    Dim '先手动启动 Clash（并打开 TUN），再重跑本脚本'
    Dim '或用 -NoTimezone -NoLang 跳过时区和语言这两步'
    Write-Host ''
    Head '选择下一步'
    Write-Host '  a) 我现在去启动 Clash，然后重跑'
    Write-Host '  b) 跳过时区和语言，只改 DNS/TUN（加 -NoTimezone -NoLang）'
    Write-Host '  c) 手动指定国家代码（加 -ManualCountry JP）'
    Write-Host ''
    exit 2
  }

  $exitInfo = Get-ExitInfo -ManualCountry $ManualCountry
  if ($exitInfo.Ok) {
    Dim ("出口: " + $exitInfo.Ip + "  " + $exitInfo.Country + " " + $exitInfo.City + "  " + $(if ($exitInfo.Timezone) { $exitInfo.Timezone } else { '(时区未知)' }) + "  [" + $exitInfo.Source + "]")
  } else {
    # 关键：失败时明确停下，不要静默继续
    Write-Host ''
    Warn ('探测出口失败: ' + $exitInfo.Reason)
    if ($exitInfo.Ip) { Dim ('已知出口 IP: ' + $exitInfo.Ip) }
    if ($exitInfo.Detail) { Dim ('详情: ' + $exitInfo.Detail) }
    if ($exitInfo.Hint) { Dim ('建议: ' + $exitInfo.Hint) }
    Write-Host ''
    Head '选择下一步'
    Write-Host '  1) 重试（网络可能只是抖了一下）'
    Write-Host '  2) 跳过时区和语言，只改 DNS/TUN'
    Write-Host '     命令：clash_switch.ps1 -Mode proxy -NoTimezone -NoLang'
    Write-Host '  3) 手动指定国家，例如日本：'
    Write-Host '     命令：clash_switch.ps1 -Mode proxy -ManualCountry JP'
    Write-Host '  4) 退出'
    Write-Host ''
    $answer = Read-Host '  选择 (1/2/3/4)'
    switch ($answer) {
      '1' {
        Write-Host ''
        Dim '重试中…'
        $exitInfo = Get-ExitInfo -ManualCountry $ManualCountry
        if ($exitInfo.Ok) {
          Dim ("出口: " + $exitInfo.Ip + "  " + $exitInfo.Country + " " + $exitInfo.City + "  " + $exitInfo.Timezone)
        } else {
          Bad '重试仍失败，退出'
          exit 2
        }
      }
      '3' {
        $cc = Read-Host '  输入两位国家代码（如 JP / US / DE / KR）'
        $exitInfo = Get-ExitInfo -ManualCountry $cc.ToUpper()
        if ($exitInfo.Ok) {
          Dim ("出口: " + $exitInfo.Ip + "  国家: " + $exitInfo.Country + "（时区需手动确认）")
        } else {
          Bad '仍失败，退出'
          exit 2
        }
      }
      '2' {
        Dim '继续，但跳过时区和语言'
        $NoTimezone = $true
        $NoLang = $true
      }
      default {
        Dim '已退出'
        exit 0
      }
    }
  }
} else {
  Dim '跳过（local 模式，或已用 -NoTimezone -NoLang）'
}

# 2. Clash 配置
Write-Host ''
Write-Host '  [2/5] 写 Clash 配置（DNS + TUN）'
Set-ClashTun $Mode | Out-Null

# 3. 系统网络 + 时区
Write-Host ''
Write-Host '  [3/5] 系统设置'
Set-SystemNetwork $Mode

if ($NoTimezone) {
  Dim '时区: 已跳过（-NoTimezone）'
} elseif ($Mode -eq 'proxy') {
  if ($exitInfo -and $exitInfo.Ok) { Set-SystemTimezone $exitInfo.Timezone | Out-Null }
  else { Warn '时区: 没有出口信息，保持当前时区' }
} else {
  Set-SystemTimezone 'Asia/Shanghai' | Out-Null
}

# 4. 浏览器语言
Write-Host ''
Write-Host '  [4/5] 浏览器语言'
if ($NoLang) {
  Dim '已跳过（-NoLang）'
} elseif ($Mode -eq 'proxy') {
  $langCode = $Lang
  if (-not $langCode -and $exitInfo -and $exitInfo.Ok) {
    if ($exitInfo.Country -and $CountryLang.ContainsKey($exitInfo.Country)) {
      $langCode = $CountryLang[$exitInfo.Country]
    }
  }
  if ($langCode) {
    Dim ('目标语言: ' + $langCode)
    if (Set-BrowserLang $langCode $LangHttpOnly) { Ok ('浏览器语言 -> ' + $langCode) }
    else { Warn '浏览器语言设置失败' }
  } else {
    Warn '没有出口国家的语言映射，跳过（可用 -Lang 手动指定）'
  }
} else {
  Clear-BrowserLang
  Ok '浏览器语言已恢复跟随系统（中文）'
}

# 5. 重启
Write-Host ''
Write-Host '  [5/5] 重启 Clash'
if ($NoRestart) {
  Dim '已跳过（-NoRestart），手动启动后生效'
} else {
  Restart-Clash $Mode
}

# 汇总
Write-Host ''
Show-Status

if ($Mode -eq 'proxy') {
  Head '下一步'
  Write-Host '  1. 如果 TUN 没自动开：到 Clash 界面点「TUN 模式」'
  Write-Host '  2. 浏览器访问 https://ip.net.coffee/dns/ 点「深度测试」验证'
  Write-Host '  3. 浏览器已关闭，需要手动重开（语言改动在重开后生效）'
}
Write-Host ''