# Clash Verge Rev DNS 诊断预览

独立 Windows 工具，原有 GUI 和默认构建不变。无参数只显示用法。不会注册计划任务、安装服务或修改 Verge 的 YAML 文件。

在项目根目录用 Windows PowerShell 5.1 编译和运行测试。

```powershell
.\tools\VergeDns\build.ps1
.\dist\GuardTests.exe
.\tools\VergeDns\DnsRegionTests.ps1
.\tools\VergeDns\SubscriptionTests.ps1
.\dist\VergeDns.exe --check
```

订阅测试使用临时配置目录，需要 Verge 进程运行。最后一条命令做 8 轮在线只读检测，分别触发内核和 Windows TXT 查询以及 HTTPS 网页访问。出口查询使用项目现有服务，随机域名和 IP 地区查询使用 ip.net.coffee。对外分享日志前请隐去出口 IP。

预览策略按解析器归属地排除 CN 和 HK。地区不符合偏好并不能单独证明查询绕过了隧道。退出码 0 表示本次各路径均有数据且通过，1 表示无法确认，2 表示发现排除地区。独立配置安全 DNS 的应用需另外验证。

## 显式选择新加坡修复方案

- `--repair-sg` 在检查未通过时尝试修复，随后复测。`--watch-sg` 在前台等待 Verge 启动、内核重启或订阅文件更新，按相同策略检查。按 Ctrl+C 结束监测。
- 仅支持已验证的规则模式、已启用的 TUN、分域解析和嗅探布局。按节点名选最多两个新加坡节点，名称不能保证实际位置。缺少匹配节点或独立节点解析规则时停止修改。
- 通过本机命名管道重载以当前磁盘配置为基础的内存副本，可能覆盖其他临时调整或短暂中断连接。将四个 DoT 上游绑定到所选节点，使用 normal 解析和 override-destination=false。未能嗅探域名的流量可能改变规则匹配。出口不可用时尝试恢复磁盘配置。停止监测后可通过 Verge 重新加载配置来撤销。
- 状态文件位于 %LOCALAPPDATA%\ClashSwitch\VergeDnsPreview。

## 可选 WLAN 实验

仅当 Windows 多网卡查询仍绕过 TUN 时考虑。用 Visual Studio x64 开发者命令行单独编译。

```bat
cl /nologo /O2 /MT /EHsc /utf-8 /std:c++17 /DUNICODE /D_UNICODE /Fodist\WlanDns.obj /Fedist\WlanDns.exe tools\VergeDns\WlanDns.cpp /link /SUBSYSTEM:WINDOWS
```

`WlanDns.exe --check` 只检查网卡是否匹配。管理员显式运行 `WlanDns.exe --restrict-wlan` 才启动动态过滤。该原型只适用于名为 WLAN 的无线网卡和 Meta 隧道（198.18.0.1/30，DNS 198.18.0.2）。匹配时限制 WLAN IPv4 TCP/UDP 目的端口 53，包括该网卡直发的局域网 DNS，不覆盖 IPv6、DoH 或其他网卡。每 1.5 秒检查一次，隧道关闭后解除。使用任务管理器结束 WlanDns.exe 可释放动态过滤。该组件不随诊断工具启动。
