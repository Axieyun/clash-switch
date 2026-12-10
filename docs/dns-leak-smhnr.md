# 为什么 Clash 的 DNS 已经改成加密 DoT，检测页还是报「中国大陆 DNS 泄露」

> 2026-12-07 实测记录。环境：Windows 11 + Clash Plus（FlClash 分支）+ TUN（gvisor）。
> 检测页：<https://ip.net.coffee/dns/>「深度测试」。

## 症状

- `patchClashConfig.dns.nameserver` 已经是 `tls://1.1.1.1`、`tls://8.8.8.8`；
- 检测页上却是一半 `<Google CDN 段>.x`（Google，正确）、一半 `<某省级电信段>.x / <另一段>.x`
  （某省级电信，泄露）。

## 根因

不是 Clash 的 DNS 配错了，是 **Windows 把同一个查询同时发给了所有网卡**。

Windows 有一条「智能多网卡名称解析」（Smart Multi-Homed Name Resolution，
SMHNR）：机器上有多个网卡时，它会把同一个域名同时问一遍所有网卡的 DNS，
谁先回用谁。开着 TUN 时：

| 网卡 | DNS | 结果 |
| --- | --- | --- |
| Clash Plus（TUN） | `198.18.0.2` → mihomo → DoT 走代理 | Google / Cloudflare（正确） |
| 以太网（物理） | `192.168.1.1`（DHCP，路由器）→ 运营商 | 198.51.100.1 / 198.51.100.2（泄露） |

两边同时有回包，检测页就会同时列出两批解析器。

实测证据：

```
> Get-DnsClientServerAddress -InterfaceAlias '以太网'
IPv4: 192.168.1.1          # 路由器的 DHCP DNS，也就是运营商 DNS

> Resolve-DnsName xxx.d.ip.net.coffee -Server 192.168.1.1
→ 权威侧看到 192.0.2.34 / 192.0.2.35 / 192.0.2.36 …

> Clash 运行配置
nameserver: tls://1.1.1.1, tls://8.8.8.8   # 这部分本来就没问题
```

## 旧实现漏掉的四件事

1. **选错网卡**：`GetDefaultAdapterName()` 取「第一个有网关的 Up 网卡」。
   TUN 一起来它排在最前面，`1.1.1.1` 被写到 `Clash Plus` 这块网卡上，
   物理网卡从头到尾没动过。
   脚本版同理：`Get-NetRoute 0.0.0.0/0 | Sort-Object RouteMetric` 取到的也是 TUN。
2. **只改 IPv4**：AAAA 查询仍然问物理网卡的 DNS（`fe80::1` / 运营商），
   域名照样暴露。
3. **没关 SMHNR**：就算物理网卡改了 DNS，只要还有第二块 Up 的网卡，
   Windows 仍会把查询并发出去。
4. **非管理员静默跳过**：程序不是管理员时只打一行日志，用户很容易以为已经修好了。

## 修复

`Core.SetSystemNetwork` / `Set-SystemNetwork`：

1. 枚举**所有物理网卡**（排除 Loopback、Tunnel、名字含 Clash/Mihomo/Meta/TUN、
   以及 198.18.0.0/16 的 fake-ip 网段），逐块写入：
   - IPv4：`1.1.1.1`、`8.8.8.8`
   - IPv6：`2606:4700:4700::1111`、`2001:4860:4860::8888`
2. 写注册表关闭 SMHNR：
   `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient`
   → `DisableSmartNameResolution = 1`
3. `ipconfig /flushdns`，并回读每块网卡的 DNS 打印出来。
4. 不再关闭 IPv6 绑定 —— 机场的 IPv6 节点还能正常用；IPv6 泄露由第 1 步的
   IPv6 DNS 解决。
5. 本地直连模式：IPv4 恢复 `223.5.5.5 / 119.29.29.29`，IPv6 恢复 DHCP，
   并删除 `DisableSmartNameResolution`。
6. 诊断面板新增一条：TUN 开着但物理网卡 DNS 还是 `192.168.x.x / 10.x.x.x /
   223.5.5.5` 时，直接提示「检测页会报中国大陆 DNS 泄露」。

## 验证

用无头 Chrome 打开检测页、执行页面自己的 `runTest('standard')`：

```
✓ 太棒了，完美！未检测到 DNS 泄露
目前出口 IP: 192.0.2.37
共检测到 15 个 DNS 解析器
 192.0.2.44    Singapore   Cloudflare  正确
 192.0.2.41    Japan       Google      正确
 …（15/15 全是 Cloudflare / Google）
```

修复前同一套流程：21 个解析器里 10 个是 `<某省级电信段>.x / <另一段>.x`（某省电信）。

命令行也可以复现（新增 `test-dns-leak.ps1`）：

```
本机物理网卡 DNS：
  以太网 IPv4: 1.1.1.1, 8.8.8.8
  以太网 IPv6: 2606:4700:4700::1111, 2001:4860:4860::8888
采集到 15 个解析器：… 结论：未检测到中国大陆 DNS，通过。
```

## 注意事项

- 改网卡 DNS、写 HKLM 都需要**管理员权限**；非管理员运行时程序现在会明确提示
  「网卡 DNS 不改，检测页仍会报泄露」。
- 代理模式下物理网卡 DNS 指向 `1.1.1.1`，这些查询要经过 TUN 才会被 `dns-hijack`
  接管。如果直接用 Clash 界面关掉 TUN（而不是用本程序的「本地直连模式」），
  DNS 会暂时不可用 —— 用本程序切一次本地模式即可恢复。
- Chrome 有自己的 DNS 缓存，改完设置后到 `chrome://net-internals/#dns`
  点一次 Clear host cache，或者重启浏览器。
