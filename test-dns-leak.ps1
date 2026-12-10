# DNS 泄露自测（只读，不改任何设置）
#
# 原理和 https://ip.net.coffee/dns/ 一样：
#   浏览器 / 系统去解析一堆随机子域名，权威 DNS 记录下是哪个递归解析器来问的，
#   再把解析器 IP 反查归属地。出现中国大陆解析器 = 泄露。
#
# 用法：
#   .\test-dns-leak.ps1
#   .\test-dns-leak.ps1 -Rounds 8

[CmdletBinding()]
param(
  [int]$Rounds = 5
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }

function New-Token {
  $chars = 'abcdefghijklmnopqrstuvwxyz0123456789'.ToCharArray()
  $s = ''
  for ($i = 0; $i -lt 20; $i++) { $s += $chars[(Get-Random -Maximum $chars.Count)] }
  return $s
}

Write-Host ''
Write-Host '==============================================' -ForegroundColor White
Write-Host '  DNS 泄露自测（只读，不改任何设置）' -ForegroundColor White
Write-Host '==============================================' -ForegroundColor White
Write-Host ''

# ---------------------------------------------------------------
# 0. 物理网卡当前 DNS —— 泄露最常见的原因就在这
# ---------------------------------------------------------------
Write-Host '本机物理网卡 DNS：' -ForegroundColor Cyan
try {
  $adapters = @(Get-NetAdapter -Physical -ErrorAction SilentlyContinue |
    Where-Object { $_.Status -eq 'Up' })
  if ($adapters.Count -eq 0) {
    Write-Host '  (没有找到物理网卡)' -ForegroundColor DarkGray
  }
  foreach ($a in $adapters) {
    $dns = @(Get-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ErrorAction SilentlyContinue |
      Where-Object { $_.ServerAddresses -and $_.ServerAddresses.Count -gt 0 })
    if ($dns.Count -eq 0) {
      Write-Host ("  {0}: (自动)" -f $a.Name) -ForegroundColor DarkGray
      continue
    }
    foreach ($d in $dns) {
      $fam = 'IPv6'
      if ($d.AddressFamily -eq 2) { $fam = 'IPv4' }
      Write-Host ("  {0} {1}: {2}" -f $a.Name, $fam, ($d.ServerAddresses -join ', '))
    }
  }
} catch {
  Write-Host ('  (读取失败: ' + $_.Exception.Message + ')') -ForegroundColor DarkGray
}
Write-Host ''

# ---------------------------------------------------------------
# 1. 出口 IP
# ---------------------------------------------------------------
$exitIp = ''
$exitCc = ''
try {
  $trace = (Invoke-WebRequest -Uri 'https://1.1.1.1/cdn-cgi/trace' -UseBasicParsing -TimeoutSec 10).Content
  if ($trace -match 'ip=([^\r\n]+)') { $exitIp = $Matches[1].Trim() }
  if ($trace -match 'loc=([^\r\n]+)') { $exitCc = $Matches[1].Trim() }
} catch { }
if ($exitIp) {
  Write-Host ("出口 IP: {0} ({1})" -f $exitIp, $exitCc) -ForegroundColor DarkGray
} else {
  Write-Host '出口 IP: 获取失败（不影响 DNS 检测）' -ForegroundColor DarkGray
}
Write-Host ''

# ---------------------------------------------------------------
# 2. 触发 DNS 查询
# ---------------------------------------------------------------
$token = New-Token
Write-Host ("触发 {0} 轮 DNS 查询…" -f $Rounds) -ForegroundColor Cyan
for ($i = 1; $i -le $Rounds; $i++) {
  $u = 'https://' + $token + '-' + $i + '.d.ip.net.coffee/pixel.gif?_=' + [DateTimeOffset]::Now.ToUnixTimeMilliseconds()
  try { $null = Invoke-WebRequest -Uri $u -UseBasicParsing -TimeoutSec 8 } catch { }
  Start-Sleep -Milliseconds 500
}

Write-Host '等待权威 DNS 汇总…' -ForegroundColor DarkGray
Start-Sleep -Seconds 3

$servers = @()
for ($i = 0; $i -lt 3; $i++) {
  try {
    $res = Invoke-RestMethod -Uri ('https://ip.net.coffee/api/dns/result/' + $token) -TimeoutSec 10
    if ($res.dns_servers) { $servers = @($res.dns_servers); break }
  } catch { }
  Start-Sleep -Seconds 2
}

if ($servers.Count -eq 0) {
  Write-Host '没有采集到任何解析器 —— DNS 可能全程走加密通道（DoH/DoT），这是好事。' -ForegroundColor Green
  exit 0
}

# ---------------------------------------------------------------
# 3. 查归属地
# ---------------------------------------------------------------
Write-Host ''
Write-Host ("采集到 {0} 个解析器：" -f $servers.Count)
Write-Host ''

$bad = 0
$n = 0
foreach ($ip in $servers) {
  $n++
  $geo = $null
  try { $geo = Invoke-RestMethod -Uri ('https://ip.net.coffee/api/geoip/' + $ip) -TimeoutSec 8 } catch { }

  $cc = ''
  $country = ''
  $city = ''
  $isp = ''
  if ($geo) {
    $cc = [string]$geo.country_code
    $country = [string]$geo.country
    $city = [string]$geo.city
    $isp = [string]$geo.isp
  }

  $isCn = ($cc -ieq 'cn')
  $tag = '正确'
  $color = 'Green'
  if ($isCn -and $exitCc -and $exitCc -ine 'cn') {
    $tag = '泄露'
    $color = 'Red'
    $bad++
  } elseif ($isCn) {
    $tag = '中国大陆'
    $color = 'Yellow'
  }

  $place = ($country + ' ' + $city).Trim()
  Write-Host ("  [{0,2}] {1,-16} {2,-22} {3,-20} {4}" -f $n, $ip, $place, $isp, $tag) -ForegroundColor $color
}

Write-Host ''
if ($bad -gt 0) {
  Write-Host ("结论：检测到 {0} 个中国大陆 DNS 解析器，仍然泄露。" -f $bad) -ForegroundColor Red
  Write-Host '  1) 确认程序是「以管理员身份运行」，再切一次「全局 TUN 模式」' -ForegroundColor Yellow
  Write-Host '  2) 上面「物理网卡 DNS」不该是 192.168.x.x / 10.x.x.x 这类路由器地址' -ForegroundColor Yellow
  Write-Host '  3) 浏览器开了「安全 DNS」的话，关掉，或换成 Cloudflare / Google' -ForegroundColor Yellow
  exit 1
} else {
  Write-Host '结论：未检测到中国大陆 DNS，通过。' -ForegroundColor Green
  exit 0
}
