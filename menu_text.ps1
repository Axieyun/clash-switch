# 菜单与提示文案（中文）
#
# 为什么单独一个文件：
#   cmd.exe 双击启动时用系统代码页（中文系统是 GBK）读 .cmd 文件，
#   文件里直接写 UTF-8 中文会乱码，甚至语法错误导致窗口一闪而过。
#   所以中文全部放在这个 .ps1 里 —— PowerShell 读 UTF-8 没问题。

[CmdletBinding()]
param(
  [ValidateSet('menu', 'proxy', 'proxyhttp', 'local')]
  [string]$Mode = 'menu'
)

[Console]::OutputEncoding = [Text.Encoding]::UTF8

switch ($Mode) {
  'menu' {
    Write-Host '  ----------------------------------------------------------------'
    Write-Host ''
    Write-Host '   [1]  全局 TUN 模式'
    Write-Host '          零国内 DNS（全 IP 型 DoT，无泄露）'
    Write-Host '          TUN + gvisor（绕开杀软 WFP 拦截）'
    Write-Host '          系统时区自动对齐代理出口'
    Write-Host '          浏览器语言自动对齐出口国家'
    Write-Host ''
    Write-Host '   [2]  本地直连模式'
    Write-Host '          TUN 关闭，走系统代理'
    Write-Host '          国内 DNS（解析最快）'
    Write-Host '          系统时区恢复北京'
    Write-Host '          浏览器语言恢复中文'
    Write-Host ''
    Write-Host '   [3]  只刷新状态'
    Write-Host ''
    Write-Host '   [4]  全局 TUN 模式（浏览器界面保持中文）'
    Write-Host '          只改 Accept-Language 头，浏览器界面文案不变'
    Write-Host ''
    Write-Host '   [0]  退出'
    Write-Host ''
  }

  'proxy' {
    Write-Host ''
    Write-Host '  正在切换到「全局 TUN 模式」…'
    Write-Host '  零国内 DNS + 时区对齐 + 语言对齐'
    Write-Host ''
  }

  'proxyhttp' {
    Write-Host ''
    Write-Host '  正在切换到「全局 TUN 模式」…'
    Write-Host '  零国内 DNS + 时区对齐；浏览器界面保持中文（只改 HTTP 头）'
    Write-Host ''
  }

  'local' {
    Write-Host ''
    Write-Host '  正在切换到「本地直连模式」…'
    Write-Host '  国内 DNS + 北京时区 + 浏览器语言恢复中文'
    Write-Host ''
  }
}
