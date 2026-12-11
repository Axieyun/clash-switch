# Clash 一键切换

**连上代理之后，把本地环境对齐到出口所在地 —— 并检查所有会泄露真实身份的地方。**

[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D4?logo=windows&logoColor=white)](#)
[![.NET](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4?logo=dotnet&logoColor=white)](#)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Release](https://img.shields.io/badge/release-v1.7.0-blue)](https://github.com/Axieyun/clash-switch/releases/latest)
[![PowerShell](https://img.shields.io/badge/PowerShell-5.1+-blue)](https://docs.microsoft.com/powershell/)

![界面](docs/screenshot.png)

> **不知道怎么用？点界面左下角的「📖 使用教程」按钮**，
> 或者直接看 [TUTORIAL.md](TUTORIAL.md)。
>
> 关于 IPv6 为什么要关：点界面上的「为什么要关？」按钮，
> 或看 [docs/ipv6-why-disable.md](docs/ipv6-why-disable.md)。

---

## 它做什么

代理能用，但还有五件事在暴露你：

| 问题 | 后果 | 本工具 |
|---|---|---|
| **DNS 泄露** | 运营商知道你访问的每个域名 | 改成 IP 型加密 DoT + 修 Windows 多网卡并发查询 |
| **WebRTC 泄露** | 网页拿到你的真实公网 IP | 写 Chrome/Edge 企业策略，实测 ICE candidate 从 6 条降到 0 条 |
| **时区不符** | IP 在日本，系统时区是北京 | 自动对齐出口时区（170 条映射） |
| **语言不符** | IP 是韩国，网站按中文返回 | 自动对齐出口语言（143 条映射） |
| **TUN 假开启** | 配置写着开启，网卡根本没建 | 一致性诊断，直接指出问题 |

## 功能一览

> **关于本文档里的 IP 地址**
>
> 文中出现的节点 IP、出口 IP、解析器 IP **全部是占位符**，已按 RFC 5737
> 替换成文档专用网段（`192.0.2.x` / `198.51.100.x` / `203.0.113.x`）。
> 真实的节点地址属于凭证级隐私，不写进公开文档。
>
> 只有公共 DNS（`1.1.1.1` / `8.8.8.8` / `223.5.5.5` 等）保持原样 ——
> 它们是产品配置的一部分，不是任何人的隐私。

**核心**

- **全局 TUN 模式** — 零国内 DNS + `ipv6=false` + TUN/gvisor + 时区语言对齐，一键完成
- **本地直连模式** — TUN 关闭 + 国内 DNS + 北京时区 + 浏览器中文
- **WebRTC 防泄漏** — 五档可切换，默认「禁止非代理 UDP」（实测有效）
- **IPv6 一键开关** — 三种粒度（仅物理网卡 / 所有网卡 / 全局），含完整说明文档
- **持续巡查** — 30 秒到 15 分钟检查关键状态，只报告不修改
- **单项还原** — 六个独立按钮，改错了单独回滚某一样
- **一致性诊断** — 区分「TUN 正常」和「配置说开启但网卡没建」

**三个实测按钮**（真的去测，不是看配置）

| 按钮 | 做什么 | 耗时 |
|---|---|---|
| **实测 DNS 泄露** | 复刻 ip.net.coffee/dns 的机制，看真实解析器归属地 | ~20 秒 |
| **出口 IP 画像** | 两个独立数据源交叉验证：机房/住宅/VPN/Tor + 欺诈分 + 五个外部黑名单 | ~2 秒 |
| **节点体检** | 用 config.yaml 里每条节点的凭据逐条实测真实出口 IP，排出该用哪条（不碰你的 Clash） | 约 2 分钟 |
| **Claude 出口** | 问 claude.ai 它实际看到的 IP（含 IPv6），对比 Cloudflare 与 GeoIP 判定 | ~3 秒 |

**调试工具**

- `--selftest` — 只读自检，检查配置完整性、出口探测、时区语言映射
- `--dns-leak` — 实测 DNS 泄露（`-e` 深度 8 轮，约 36 条记录）
- `--ip-risk` — 查 IP 风险画像（两个数据源 + 交叉验证）
- `--scamalytics [ip]` — 只查 Scamalytics 欺诈分（第二数据源，调试用）
- `--claude-exit` — 探测 Claude 实际出口（含 IPv6）
- `--ipv6 status|off|on` — IPv6 开关
- `--webrtc-test` — 实际跑一次无头 Chrome，检测 WebRTC 是否泄漏
- `test-dns-leak.ps1` — 纯本地 DNS 泄露检测，不依赖第三方网站
- `tools/gh-upload.py` — git push 卡住时用 Contents API 推文件

**界面**

- **双主题** — 深色/亮色实时切换，标题栏和系统托盘菜单跟着变
- **系统托盘** — 关闭收进托盘，右键菜单快速切换模式
- **状态徽章** — 圆角色块显示正常/注意/异常
- **动画** — 徽章渐变过渡、巡查指示灯呼吸、按钮悬停反馈
- **窗口圆角** — Win11 原生 DWM，Win10 回退 Region
- **悬浮说明** — 所有控件都有 tooltip

## 界面

| 深色（默认） | 亮色 |
|---|---|
| ![](docs/screenshot.png) | ![](docs/light.png) |

配色取自 VS Code Dark+ 和 GitHub Light / Notion，低饱和中性色。

---

## 前置条件：你需要先有一个能用的代理客户端

**本项目不提供代理服务，也不管理订阅。** 它只在你已经连上代理之后，
帮你把本地环境（时区、语言、WebRTC、DNS）对齐到出口所在地。

所以第一步是**先装一个客户端**。这里提供两个选择：

### 选择 A：从官网下载（推荐）

**<https://clashplus.io>**

| 平台 | 链接 |
|---|---|
| Windows x64 | <https://clashplus.io/ClashPlus-1.2.7-x64-setup.exe> |
| macOS Intel | <https://clashplus.io/ClashPlus-1.2.7-x64.dmg> |
| macOS Apple Silicon | <https://clashplus.io/ClashPlus-1.2.7-arm64.dmg> |
| Android / 鸿蒙 / iOS / Linux | 见官网 |

**优点**：总是最新版、来源可验证、官方渠道分发不涉及再分发问题
**缺点**：需要能访问 clashplus.io（如果还没有代理，可能打不开）

### 关于「先有鸡还是先有蛋」

唯一的不方便：访问 clashplus.io 本身可能需要先有代理。

**本仓库不再提供离线安装包。** 之前这里放过一个 1.2.6 的备份，已经移除 ——
它是第三方**闭源商业软件**（`All rights reserved`），再分发不构成任何授权，
而且是 34 MB 的未签名二进制。

卡在这一步的话，可以：

- 用手机热点 / 别人的节点临时过渡一下，装上再更新
- 或者改用其它你能拿到的客户端（本项目支持多种，见下文「支持的客户端」）

→ 说明见 **[downloads/README.md](downloads/README.md)**

> [!IMPORTANT]
> `downloads/` 里的安装包**不是本项目的产物**，是第三方软件（版权方 clashplus.io）。
> 涉及版权和版本更新，**优先用官网**。

### 也可以选别的客户端

本项目只对 **mihomo 内核系**（Clash Verge Rev / Clash for Windows / Mihomo Party / Clash Plus）
提供完整的自动化配置。用别的客户端（v2rayN、sing-box、Hiddify…）时，
时区对齐、语言对齐、WebRTC 防护这些仍然可用，但「全局 TUN 模式」那套
会自动改配置的功能用不了。

开源客户端推荐（可以合法分发、有社区支持）：

- [Clash Verge Rev](https://github.com/clash-verge-rev/clash-verge-rev) — GPL-3.0
- [FlClash](https://github.com/chen08209/FlClash) — GPL-3.0
- [mihomo](https://github.com/MetaCubeX/mihomo) — MIT（内核）

---

## 两种用法

### 一、图形界面（推荐给日常使用）

下载 [最新 Release](https://github.com/Axieyun/clash-switch/releases/latest) 里的 **`ClashSwitch.exe`**，双击打开。

> 改时区、改网卡需要管理员权限。程序启动时如果检测到没有管理员权限，
> 会提示你可以「以管理员身份重启」（界面右下角的橙色按钮也能随时提权）。

**出口 IP 可以隐藏。** 点「出口 IP」那一行右侧的 `隐藏` 按钮，IP 会变成
`***.***.***.***`，按钮变成 `显示`。设置会记住（存在
`%LOCALAPPDATA%\ClashSwitch\settings.ini`），下次打开还是隐藏状态。

隐藏只打码 IP 本身，**国家、城市、时区仍然显示** —— 这样截图或共享屏幕时
既不会暴露代理服务器地址，又能看出工具确实识别对了地区。
日志和 `--selftest` 输出里的 IP 会一起打码。

界面分三块：

```
┌─ 当前状态 ─────────────────────────────────────────┐
│  Clash 程序   自动探测到的客户端路径                │
│  配置目录     自动探测到的配置目录                  │
│  TUN          开启 / 关闭（含网卡名）               │
│  DNS          加密 IP 型 / 国内                     │
│  TUN 栈       gvisor / system / mixed               │
│  系统时区     当前时区 + UTC 偏移                   │
│  浏览器语言   Accept-Language + 界面语言            │
│  出口 IP      IP + 国家 + 城市 + 时区      [隐藏]   │
└─────────────────────────────────────────────────────┘
┌─ 操作 ─────────────────────────────────────────────┐
│  [ 全局 TUN 模式 ]  [ 本地直连模式 ]  [刷新] [目录] │
│  □不改时区 □不改语言 □界面保持中文 □不重启         │
│  手动指定国家: [  ]（两位代码，如 JP / KR / US）    │
└─────────────────────────────────────────────────────┘
┌─ 日志 ─────────────────────────────────────────────┐
│  [1/5] 探测代理出口 …                               │
└─────────────────────────────────────────────────────┘
```

### 二、命令行脚本（适合放进自动化）

```powershell
# 看状态
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Status

# 全局 TUN
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Mode proxy

# 本地直连
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Mode local
```

也可以直接双击 **`start.cmd`**，用数字菜单选。

**可选参数**

| 参数 | 作用 |
|---|---|
| `-NoTimezone` | 不改系统时区 |
| `-NoLang` | 不改浏览器语言 |
| `-LangHttpOnly` | 只改 HTTP 头，浏览器界面保持中文 |
| `-Lang ja` | 手动指定语言 |
| `-ManualCountry JP` | 手动指定国家（探测失败时用） |
| `-NoRestart` | 不重启 Clash |
| `-ClashExe <路径>` | 手动指定 Clash 程序 |

---

## 两种模式做了什么

| 项目 | 全局 TUN 模式 | 本地直连模式 |
|---|---|---|
| TUN | 开启，`stack: gvisor` | 关闭 |
| `auto-route` | 开启 | — |
| Clash DNS | `tls://1.1.1.1` `8.8.8.8` `1.0.0.1` `8.8.4.4` | `223.5.5.5` `119.29.29.29` |
| 网卡 DNS | `1.1.1.1, 8.8.8.8` | `223.5.5.5, 119.29.29.29` |
| 网卡 IPv6 | 关闭 | 恢复 |
| **系统时区** | **跟随代理出口** | **北京 UTC+8** |
| **浏览器语言** | **跟随出口国家** | **跟随系统（中文）** |

执行顺序：

```
[1/5] 探测代理出口      IP → 国家 → 城市 → 时区（最多试 7 个 IP 源 + 6 个地理源）
[2/5] 写 Clash 配置     零国内 DNS + TUN + gvisor 栈
[3/5] 系统设置          网卡 DNS / 关闭 IPv6 / 系统时区
[4/5] 浏览器语言        Accept-Language / 界面语言
[5/5] 重启 Clash        并等待 TUN 恢复
```

---

## 为什么是这些设置（每一条都对应一个实测过的坑）

### 1. DNS 必须用 **IP 型** 加密协议

```
✗  https://dns.cloudflare.com/dns-query     域名型，必须先解析它自己
✗  https://doh.pub/dns-query                域名型 + 国内服务器
✓  tls://1.1.1.1                            IP 型，直接建 TLS
```

域名型 DoH 需要先做一次**明文查询**来解析自己的域名，而那次明文查询在国内会被运营商劫持。

实测：从某省移动发往 `1.1.1.1` 的明文 UDP 查询，被抢答成 `192.0.2.32`。
所以配置看起来完全正确，泄露报告里仍会出现某运营商的解析器。

IP 型 DoT 直接连 IP，**没有任何可被劫持的环节**。

### 2. TUN 栈必须是 `gvisor`

```
system / mixed  →  走 Windows TCP/IP 栈 → 杀软 WFP 驱动拦截 → 全部超时
gvisor          →  用户态协议栈，绕开 WFP                → 正常
```

实测（火绒安全）：用 `mixed` 时 TUN 网卡是 Up、路由正确、DNS 也解析成 fake-ip，
但 `Get-NetAdapterStatistics` 显示**收发计数恒为 0**，所有连接超时。
换成 `gvisor` 后立刻正常。

如果你用的是其他杀软（360、卡巴斯基等）且 TUN 连不上，先试这一条。

### 3. 网卡 DNS 必须填 `1.1.1.1`，**不能填 `127.0.0.1`**

```
✗  127.0.0.1   回环不进 TUN，被 ICS（Internet 连接共享）在 53 端口接住，
               再由 ICS 转发给运营商 DNS → 泄露
✓  1.1.1.1     发往它的 53 端口流量进 TUN，被 dns-hijack 劫持到 Clash
```


### 4. WebRTC 会绕过代理暴露真实 IP

STUN 请求走 UDP，**不经过系统代理**。即使 HTTP 流量都在走代理，
WebRTC 仍能直接向 STUN 服务器发问，拿回你的真实公网 IP。

实测（代理出口 `203.0.113.45` 日本）：

```
不设策略：                ICE candidate 6 条，srflx = 203.0.113.77   ← 真实 IP
disable_non_proxied_udp： ICE candidate 0 条，无 srflx               ← 完全挡住
```

判定标准和 [ip.net.coffee/webrtc](https://ip.net.coffee/webrtc/) 一致：
**STUN 拿到的公网 IP ≠ 代理出口 IP 就是泄漏**。

界面上的 `WebRTC:` 下拉框有五档，鼠标悬停 `?` 看当前档位说明：

| 档位 | 策略值 | 效果 |
|---|---|---|
| 不设策略 | 删除注册表值 | 浏览器默认，会泄漏 |
| 默认（对照用） | `default` | 行为同上，但 `chrome://policy` 可见 |
| 只挡内网 IP | `default_public_interface_only` | 挡内网 IP，公网仍可能暴露 |
| 全开（最宽松） | `default_public_and_private_interfaces` | 几乎不设防 |
| **★ 禁止非代理 UDP（推荐）** | `disable_non_proxied_udp` | **实测有效，默认选中** |

策略写在注册表（需要管理员权限）：

```
HKLM\Software\Policies\Google\Chrome\WebRtcIPHandling
HKLM\Software\Policies\Microsoft\Edge\WebRtcIPHandling
```

**改完必须完全退出浏览器再打开**才生效 —— Chrome 只在启动时读一次策略。

点「检测」按钮会实际跑一次无头 Chrome，把 STUN 结果和代理出口对比。

### 5. 网卡 IPv6 必须关闭（`ipv6 = false` + 关绑定，两件事都要做）

**为什么**：你的代理规则大多只匹配 IPv4 / A 记录，但 Anthropic 同时有 AAAA 记录。
IPv6 请求没命中规则就会**直连出去，绕过代理**，而代理日志里看不到。

实测过的分裂：同一时刻通用出口 `203.0.113.45` 判日本，
Claude 出口 `2001:db8:…` 判韩国 —— 这就是「软件说对了、网页说不对」的真相。

**怎么做（两层，都要做）**：

1. **Clash 配置里**：`ipv6: false`（「全局 TUN 模式」已自动写入）
2. **系统网卡上**：关掉 `ms_tcpip6` 绑定（界面「关闭 IPv6」按钮 / `--ipv6 off`）

完整说明见 [docs/ipv6-why-disable.md](docs/ipv6-why-disable.md)，或点界面上的「为什么要关？」。

AAAA 查询走 IPv6，而很多分流规则只处理 IPv4，DNS 就绕过了代理。

### 6. Clash 的配置有两处，都得改

```
%APPDATA%\<客户端目录>\
├── shared_preferences.json    真正的源头（overrideDns=true 时生效）
├── profiles\<id>.yaml         订阅原文（overrideDns=false 时生效）
└── config.yaml                生成物！手改无效，每次启动被重写
```

**订阅会自动同步并覆盖 profile**，所以脚本两处都写。

### 7. 以管理员启动的 Clash 会随脚本退出而被杀

`Start-Process` 启动的子进程会跟随父进程退出。脚本用 `explorer.exe` 代启，
让它脱离脚本的进程树。

### 8. 浏览器语言存在 JSON 里，注册表无效

实测：写 `HKCU\Software\Google\Chrome\intl.accept_languages`，**Chrome 完全忽略**。

真正的位置：

```
%LOCALAPPDATA%\Google\Chrome\User Data\Default\Preferences
  intl.accept_languages     HTTP Accept-Language 来源
  intl.selected_languages   必须同步

%LOCALAPPDATA%\Google\Chrome\User Data\Local State
  intl.app_locale           界面语言，决定 navigator.language
```

而且 `accept_languages` **不能手写 q 值**（浏览器会自己算）：

```
✗  "ja,ja-JP;q=0.9,en;q=0.8"   头里变成 ja,ja-JP;q=0.9;q=0.9,...
✓  "ja,en-US,en"               头里变成 ja,en-US;q=0.9,en;q=0.8
```

---

## 线路优化：怎么最快稳定到达美国出口

如果你的机场节点延迟高、抖动大（Claude 流式输出卡顿），看这份文档：

**[docs/chain-proxy-us.md](docs/chain-proxy-us.md)**

里面讲清楚了三件事：

1. **为什么「换节点」可能没用** —— 如果所有节点指向同一个入口 IP，
   第一跳完全一样，差别只在机场内部路由（你看不到也改不了）
2. **真链式代理怎么做** —— `relay` 类型把「机场节点 → 你的美国 VPS」串起来，
   附 VLESS+Reality / Hysteria2 两种配置模板
3. **为什么 Claude 要用 `fallback` 而不是 `url-test`** ——
   `url-test` 会因为测速抖动频繁切换，每次切换现有连接全断，流式输出直接中断

**一个反直觉的结论**：别为了 Claude 追求「美国 IP」。
Claude 支持日本，`loc=JP` 是正常的。真正影响体验的是**抖动**，
不是国家。先解决抖动。

---

## 地区支持

### 时区：170 条映射

覆盖亚洲、欧洲、美洲、大洋洲、非洲的主要代理节点地区。

```
亚洲   日本 韩国 中国 香港 澳门 台湾 蒙古 新加坡 马来 泰国 越南 印尼
       菲律宾 文莱 柬埔寨 老挝 缅甸 印度 巴基斯坦 孟加拉 斯里兰卡
       尼泊尔 不丹 马尔代夫 阿富汗 哈萨克 乌兹别克 吉尔吉斯 塔吉克
       土库曼 阿联酋 沙特 卡塔尔 科威特 巴林 阿曼 伊拉克 约旦 黎巴嫩
       叙利亚 也门 巴勒斯坦 以色列 土耳其 伊朗 格鲁吉亚 亚美尼亚
       阿塞拜疆 俄罗斯（各时区）

欧洲   英国 爱尔兰 法国 德国 奥地利 瑞士 列支敦士登 荷兰 比利时 卢森堡
       西班牙 葡萄牙 意大利 马耳他 希腊 塞浦路斯 瑞典 挪威 丹麦 芬兰
       冰岛 波兰 捷克 斯洛伐克 匈牙利 罗马尼亚 保加利亚 克罗地亚
       斯洛文尼亚 塞尔维亚 波黑 黑山 北马其顿 阿尔巴尼亚 俄罗斯
       乌克兰 白俄罗斯 摩尔多瓦 立陶宛 拉脱维亚 爱沙尼亚

美洲   美国（四个时区）加拿大 墨西哥 危地马拉 哥斯达黎加 巴拿马 古巴
       多米尼加 波多黎各 洪都拉斯 萨尔瓦多 尼加拉瓜 伯利兹 牙买加
       特立尼达 海地 巴西 阿根廷 智利 哥伦比亚 秘鲁 委内瑞拉 厄瓜多尔
       玻利维亚 巴拉圭 乌拉圭 圭亚那 苏里南

大洋洲 澳大利亚（五个时区）新西兰 斐济 巴新 关岛 新喀里多尼亚 萨摩亚 汤加

非洲   南非 埃及 尼日利亚 肯尼亚 埃塞俄比亚 加纳 坦桑尼亚 乌干达 摩洛哥
       阿尔及利亚 突尼斯 利比亚 塞内加尔 科特迪瓦 喀麦隆 毛里求斯 马达加斯加
```

**三层兜底**：内置映射表 → .NET 直接识别 IANA（Win11 / .NET 6+）→ 保持原样并提示。

每条映射的 Windows 时区 ID 都用 `TimeZoneInfo.GetSystemTimeZones()` 校验过，
确保真实存在（曾经发现 `Europe/Minsk` 映射到不存在的 `Minsk Standard Time`，
正确名称是 `Belarus Standard Time`）。

### 语言：143 条映射

```
JP → ja    KR → ko    CN → zh-CN   HK → zh-HK   TW → zh-TW
SG → en-SG MY → ms    TH → th      VN → vi     ID → id
DE → de    FR → fr    NL → nl      ES → es     IT → it
GB → en-GB US → en-US CA → en-CA   AU → en-AU  BR → pt-BR
RU → ru    TR → tr    AE → ar      IL → he     IN → en-IN
…（共 143 个）
```

换节点后重跑一次就自动跟随。

> 例：当前出口 `198.51.100.11 KR Seoul`，自检输出
> `Asia/Seoul → Korea Standard Time`、`KR → ko`，切一次就把系统时区设成
> 韩国时间、浏览器语言设成韩语。

---

## 支持的客户端

按「运行中的进程 → 常见安装位置 → 注册表卸载项」自动查找：

- Clash Plus（MyClash）
- Clash Verge / Clash Verge Rev
- Clash for Windows
- Mihomo Party
- 任何使用 `shared_preferences.json` 的 mihomo 内核客户端

配置目录依次探测：

```
%APPDATA%\Clash Plus\Clash Plus
%APPDATA%\clash-verge
%APPDATA%\io.github.clash-verge-rev.clash-verge-rev
%APPDATA%\mihomo-party
%APPDATA%\Clash for Windows
%USERPROFILE%\.config\clash
```

找不到就用 `-ClashExe <路径>`（脚本）或界面里的「打开配置目录」确认位置。

---

## 验证方法

### DNS 有没有泄露

浏览器打开 <https://ip.net.coffee/dns/>，点**「深度测试」**（不是「快速测试」）。

看到「**未检测到 DNS 泄露**」且所有条目状态是「正确」就算通过。

### 语言对不对

浏览器打开 <https://httpbin.org/headers>，看 `Accept-Language`。

或在控制台：

```javascript
navigator.language      // 应该等于代理所在国家的语言
navigator.languages
```

### 时区对不对

```powershell
Get-TimeZone | Select Id, BaseUtcOffset
```

### 程序自身自检

```powershell
.\ClashSwitch.exe --selftest
```

只读，不改任何配置。结果会同时写到 exe 旁边的 `selftest.txt`。

输出示例：

```
[1] 读 Clash 配置
  [OK] 外层 15 键 / 内层 11 键
  nameserver: tls://1.1.1.1, tls://8.8.8.8, tls://1.0.0.1, tls://8.8.4.4
  stack:      gvisor

[2] JSON 往返测试（只改内存，不落盘）
  [OK] nameserver 完整保留
  [OK] stack 一致
  [OK] 外层键数量不变

[3] 出口探测
  [OK] 198.51.100.11  KR Seoul  Asia/Seoul  [ipwho.is]

[4] 时区映射
  [OK] Asia/Seoul → Korea Standard Time

[5] 语言映射
  [OK] KR → ko

=== 自检完成，失败项: 0 ===
```

---

## 出口 IP 画像（机房 / 住宅 / VPN）

只看「国家/城市」不够。同样是日本 IP，**AWS 东京机房** 和 **日本家庭宽带**
在很多服务眼里是完全不同的：

| 类型 | Claude / ChatGPT | 流媒体 | 电商风控 |
|---|---|---|---|
| 住宅 IP | 通过率高 | 通常可用 | 低风险 |
| 机房 IP | 风控较严 | 多数屏蔽 | 中风险 |
| VPN / 代理 | 高风险 | 屏蔽 | 高风险 |
| Tor | 几乎必拒 | 屏蔽 | 极高风险 |

### 怎么用

**界面**：点「出口 IP 画像」按钮

**命令行**：

```powershell
.\ClashSwitch.exe --ip-risk          # 查当前出口
.\ClashSwitch.exe --ip-risk 1.1.1.1  # 查指定 IP
```

**输出示例**（实测 AWS 东京）：

```
  IP        203.0.113.45
  位置      Japan Tokyo Tokyo
  属性      机房
  ASN       AS16509  AWS EC2 (ap-northeast-1)
  ISP       Amazon.com, Inc.
  反向解析  ec2-54-249-108-239.ap-northeast-1.compute.amazonaws.com
  数据来源  ip-api.com
  时区      Asia/Tokyo

  风险评估  中风险：机房 IP，Claude/ChatGPT 风控较严，住宅 IP 通过率更高

  来源      Scamalytics  203.0.113.45
  欺诈分    5/100  低风险
  机房代理  服务器 · 机房
  判定      中风险（机房 IP，对 Claude/ChatGPT 算中风险）
  黑名单    全部未命中

  交叉验证  两源一致（中风险）  [中风险]
```

### 数据来源：两个独立源 + 本地增强

**不依赖单一第三方接口。** 原来只调 `ip.net.coffee/api/iprisk`，
那家挂了就完全不能用。现在改成三层：

**① 本地判定（完全离线，不怕任何 API 挂）**

| 手段 | 说明 |
|---|---|
| 私有网段 | RFC1918 / CGNAT / 169.254 / 198.18（fake-ip） |
| **反向 DNS** | `System.Net.Dns` 直接查 PTR，不需要任何 API |
| **rDNS 关键词** | `compute.amazonaws.com` → 云主机；`pppoe`/`dynamic` → 家用宽带 |
| **内置 ASN 表** | AWS / GCP / Azure / 阿里 / 腾讯 / Cloudflare / Hetzner / Vultr… |
| **Tor 出口列表** | 从 torproject.org 下载后缓存 6 小时 |

**② 远程源（按优先级，谁先回用谁）**

| 源 | 特点 |
|---|---|
| `ip-api.com` | 免费，字段最全（有 `hosting` / `proxy` / `mobile` 布尔值） |
| `ipwho.is` | 免费，有 ASN 和 ISP |
| `ipinfo.io` | 免费额度有限但质量高 |

**③ 兜底推断**

ASN 名称含 `cloud` / `hosting` / `server` → 判为机房。

---

### 容错实测

故意跳过数据源验证过：

```
跳过 ip-api        → 自动用 ipwho.is，判定仍是「机房」✓
跳过 ip-api+ipwho  → 自动用 ipinfo.io，判定仍是「机房」✓
全部跳过           → 纯本地 rDNS 判定，仍是「机房」✓
```

输出里会显示 `数据来源` 和 `本地佐证`，你能看出这次判断靠的是什么。

### 字段说明

| 字段 | 来源 |
|---|---|
| `is_datacenter` / `isResidential` | ip-api.com 的 `hosting` + 本地 rDNS/ASN 交叉验证 |
| `is_vpn` / `is_proxy` / `is_mobile` | ip-api.com |
| `is_tor` | 本地 Tor 出口列表 |
| `asn` / `asOrganization` | 三个 API 任一 + 内置表补充 |
| `rdns` | API 或本地 PTR 查询 |

## 节点体检（v4.6）

机场给的节点名**完全不含可信信息**：「亚洲99」「日本31-sk」「韩国1090原生」。
同一个名字今天的出口 IP 可能和昨天完全不同，写着「日本」出口也许在别处。

点「节点体检」，程序会：

1. 读 `config.yaml` 的 `proxies:` 段（那里有每条节点的完整凭据）
2. **每条节点单独起一个临时 mihomo 内核**，通过它发一次请求看出口 IP
3. 用两个数据源并发查画像，按「出口质量优先、延迟其次」排序
4. 测完就关，**不改、不重启你正在用的 Clash**

实测你这台机器的 15 条节点，107 秒出结果：

```
  #  节点                     出口 IP          地区        出口属性
  1  越南原生1个小时换ip-sk  198.51.100.15   VN Hanoi    干净住宅
  2  亚洲78                  198.51.100.12    KR Gunpo    干净住宅
  3  亚洲76-苹果app上架...  198.51.100.13   KR Yangcheon-gu  干净住宅
  4  印度02                  198.51.100.16   IN Mumbai   机房
  ...
  13 亚洲99                  198.51.100.11    KR Gunpo    住宅代理池
```

### 一些实测结论

- **「亚洲」不是一个地方**：亚洲99/78/76 都在**韩国**，而 `韩国1090原生` 反而不稳定
- **「sk」后缀的都是机房**：美国1060sk/1061sk、日本53sk/31-sk、马来西亚33sk、泰国88sk、台湾99sk —— 全是机房
- **「原生」不保证干净**：越南那条确实是干净住宅，但亚洲99 读者看名字完全想不到它是住宅代理池
- **链式代理单测不了**：`「链式代理」日本31-sk` 依赖「韩国1090原生」，搞错会报 —— 程序会标出来而不是当成故障

### 为什么要下载一个内核

Clash Plus 自带的 `MyClashCore.exe` 是定制包装版（第一个参数是 unix socket 名，
传 `-d` 会直接 panic），没法当普通内核用。所以首次使用会从官方 release
下载一份官方 mihomo（GPL 开源，约 21 MB，存在 `%LOCALAPPDATA%\ClashSwitch\bin`）。
本程序不打包也不分发它。

---

## 两个数据源交叉验证（v4.4 新增）

一个源说了不算。程序会**同时**问两家（并发，总耗时仍是约 2 秒）：

| 源 | 提供什么 |
|---|---|
| `ip-api.com` + 本地规则 | `hosting` / `proxy` / `mobile` 布尔值、ASN、rDNS 关键词 |
| **Scamalytics** | 欺诈分 0~100、机房/服务器/VPN/Tor/公开代理/Web 代理、五个外部黑名单、`Connection type` |

然后把两个结论摆在一起，**取更保守的那个** ——
出口判错的代价（Claude 直接封号）远大于判过严的代价（多切一次线路）。

### Scamalytics 是什么，为什么不申请 API

它是全球反欺诈行业的标准数据源之一，给的不是推断而是**观测**：
它们自己有流量侧的欺诈网络视图，按 ASN 整体风险 + 具体 IP 观测给出欺诈分。

官方 API 要注册（免费档 5,000 次/月），但**公开查询页 `/ip/{ip}` 免费、无鉴权、
已经包含免费档的全部字段**，所以直接抓页面，不需要 key。
完整的逆向分析（入口探测、页面结构、字段实测、限流结论、改版后怎么修）
在 [docs/scamalytics-reverse-engineering.md](docs/scamalytics-reverse-engineering.md)。

### 交叉验证实测价值（真实案例）

问 `192.0.2.61`（Tor 出口）：

```
ip-api       → VPN/代理，高风险
Scamalytics  → 欺诈分 33/100、Tor Exit Node=Yes、命中 Firehol + IPsum 黑名单
综合         → 极高风险
```

单看本地规则（rDNS + ASN 表）根本判不出这是 Tor ——
Scamalytics 的 Tor 标记和外部黑名单才是硬证据。

### 为什么「住宅代理」比「机房」还差（真实案例，2026-12）

实测：一个「韩国住宅 IP」登录 Gemini 报「地区不支持」，
同一个账号换成日本的机房 IP 反而正常。

为什么？因为那个韩国 IP 是**住宅代理池**里的一个：

- IP 段注册在 SK Broadband 名下（看起来像家宽）
- 但机器实际托管在代理商 **某商用住宅代理** 的机房
- 按流量 / 按 IP 租给很多人，刚上线 **1 天**

Google 的反欺诈是全世界最强的，尤其擅长识别这种池子。它掌握三类证据：

**① 代理库命中**

Scamalytics 能查到 某商用住宅代理，Google 自己有库，还会买商用库。

**② IP 太新**

刚进代理池的 IP 正被几十个用户共享，流量特征从「安静的家宽」
突然变成「大量并发 AI 会话」——这是最强的滥用信号。

**③ 地理位置自相矛盾**

| 数据源 | 位置 |
|---|---|
| ip-api | 京畿道军浦市（住宅区） |
| Scamalytics | 首尔中区**退溪路**（一条具体街道，正是代理机房所在） |

一条 DSL 家宽线路不可能同时位于军浦的住宅区和首尔中区的写字楼。
Google 自己的库看到的也是这种矛盾，当它无法有信心地把你定位到某个支持的地区时，
它不会说「我不确定你在哪」，它只会说「你的地区不支持」。

> 顺带一个事实：**韩国本身是支持** Gemini 的
> （[Gemini Web 应用](https://support.google.com/gemini/answer/13575153?hl=en) 230+ 国家/地区，含 Korean；
> [AI Studio / Gemini API](https://aistudio.google.com/docs/available-regions) 名单里也有 South Korea），
> 所以那句提示根本不是字面意思。

**日本那个为什么行？** 它是一个干净的 AWS 机房 IP：
不在任何代理库里、没有滥用历史、所有数据源一致认定是东京。

### 但更重要的是：单个 IP 的评分会骗你

上面那套「代理库 / 太新 / 位置矛盾」是解释**为什么**会被拦。
实际用的时候还有一个更常见的陷阱 —— **同一段里有的标了、有的没标**。

实测（2026-12，同一批节点）：

| 节点 | 出口 IP | Scamalytics 判定 | 登 Gemini |
|---|---|---|---|
| 亚洲99 | `203.0.113.72` | **住宅代理池** | ❌ 地区不支持 |
| 亚洲78 | `203.0.113.214` | **干净住宅** | ❌ 地区不支持 |

同一个 `/24`（`203.0.113.x`），一个被判代理池、一个被判干净住宅，
**但两个都登不上 Gemini**。

原因：住宅代理服务商是按 **/24 甚至 /16 整段**租出去的，
同一段就是同一家、同一批机器。Scamalytics 的标记是按单个 IP 的
**滥用历史**算的 —— 刚上线、还没被举报的那个 IP 自然显示「干净」。
那只是「还没被记录」，不等于「没问题」。

> **v4.9.0 起，节点体检会做「同 /24 传染」**：同一段里只要有一个被判
> 代理池/黑名单，同段其它 IP 也会被标 `同段有代理池` 并降权。
> 实测有效 —— 亚洲78 从第 2 名掉到第 12 名，排到所有机房节点之后。

### 所以，结论要改一下

> **「住宅 IP 通过率更高」只对「真住宅」成立。
> 商用住宅代理（ISP proxy）比干净机房 IP 更糟。**

因为它是「被指纹化成代理 + 几十人共享 + 地理位置混乱」三件事叠加；
而干净机房 IP 只有「数据中心」这一个标签。

所以看到交叉验证写着「住宅代理出口」时，它比「机房」更值得重视 —— 别当好消息。

### 两个反直觉的坑

1. **欺诈分低 ≠ 能过 AI 风控。** AWS 东京只有 5/100，但它 `Datacenter=Yes` +
   `Server=Yes`，对 Claude/ChatGPT 来说仍然是机房。所以合成判定里
   「机房/服务器」至少算「中风险」，不照抄 Scamalytics 的「低风险」。
2. **分数不等于等级。** 50 分仍叫 `Medium Risk`。不要自己按分数切等级，
   直接读页面给的文字。

### 隐私边界

只查询**用户自己的出口 IP**，每次切线路最多 1 次，加 10 分钟内存缓存；
私有地址（10./172.16-31./192.168./100.64-127. 等）直接跳过，不发任何请求。
任何一个源挂掉都只是「这个源不可用」，不影响另一个源，也不影响本地判定。

---

## 附：ip.net.coffee 的字段参考（已不作为主源）

> 早期版本用 `ip.net.coffee/api/iprisk` 做单一数据源，那家挂了就没得用，
> 现在改成了 `ip-api.com` / `ipwho.is` / `ipinfo.io` + 本地规则 + Scamalytics
> 多源容错（见上一章）。这张表留作字段含义的参考 —— 下面这些概念
> 在现在的输出里仍然一一对应，只是名字换了来源。

| 字段 | 含义 |
|---|---|
| `is_datacenter` | 是否机房 IP |
| `isResidential` | 是否住宅 IP |
| `is_vpn` / `is_proxy` / `is_tor` | 是否被标记为 VPN / 代理 / Tor |
| `is_crawler` / `is_abuser` | 是否爬虫 / 有滥用记录 |
| `is_mobile` | 是否移动网络 |
| `company_type` | `hosting` / `isp` / `business` / `education` |
| `asn` / `asOrganization` | 自治系统号与运营方 |
| `rpki_status` | 路由完整性（`valid` / `invalid`） |
| `abuser_score` | 滥用评分（`Low` / `Elevated` / `High`） |
| `trust_score` | 综合信任分 0-100 |
| `rdns` | 反向解析（常能看出是不是云主机） |

---

## 实测 DNS 泄露（不只看配置）

### 为什么之前的检查会误报

旧版的一致性检查只看**网卡 DNS 配置**是不是 `1.1.1.1`，但配置对 ≠ 行为对。

实测过一台机器：配置写着 `1.1.1.1`，实际仍有 **13 个某运营商南京的解析器**在应答。

典型原因：

- Windows SMHNR 会把查询**同时发给所有网卡**（物理网卡还在用路由器的运营商 DNS）
- Clash 内核没重载配置，实际还在用旧 DNS
- Clash 的 `nameserver` 上游本身是国内的

### 现在的检测方式

复刻 [ip.net.coffee/dns](https://ip.net.coffee/dns/) 的机制 —— **看真实行为，不是看配置**：

```
1. 生成随机 token
2. 访问 https://{token}-{i}.d.ip.net.coffee/pixel.gif  （5 或 8 轮）
   net.coffee 的自建权威 DNS 会记录下「哪个递归解析器来问的」
3. 轮询 /api/dns/result/{token} 拿到解析器 IP 列表
4. 对每个 IP 查 /api/geoip/{ip} 得归属地
5. 判定：出口在境外 且 有中国大陆解析器 → 泄露
```

**判定标准与网页完全一致**（逆向自页面 JS）：

```javascript
hasChinaDNS    = 任一解析器 country_code === 'cn'
userNotInChina = 用户出口国家 !== 'cn'
isLeaked       = hasChinaDNS && userNotInChina
```

### 怎么用

**界面**：点「实测 DNS 泄露」按钮（约 20 秒）

**命令行**：

```powershell
.\ClashSwitch.exe --dns-leak        # 快速 5 轮，约 27 条记录
.\ClashSwitch.exe --dns-leak -e     # 深度 8 轮，约 36 条记录（和网页「深度测试」一致）
```

> 轮数决定收集到的解析器数量。网页的「深度测试」用 8 轮，
> 实测同样得到 36 条记录 —— 两边一致。

**独立的 Python 脚本**（不需要 .NET）：

```powershell
python tools\dns-leak-test.py       # 快速
python tools\dns-leak-test.py -e    # 深度
```

输出示例（实测）：

```
IP                国家            城市            ISP
----------------------------------------------------------------------
192.0.2.31   China         City-B       China Mobile  泄露
192.0.2.33    China         City-B       China Mobile  泄露
192.0.2.43    Japan         Tokyo         Cloudflare
192.0.2.42    Japan                       Google
----------------------------------------------------------------------

[!!] 检测到 DNS 泄露
     出口在境外，但有 10 个中国大陆解析器在应答
```

---

## DNS 已经加密了，检测页还报泄露？

**这是 Windows 的 SMHNR 问题，不是 Clash 配错了。**

Windows 有一条「智能多网卡名称解析」（Smart Multi-Homed Name Resolution）：
机器上有多个网卡时，它会把同一个域名**同时问一遍所有网卡的 DNS**，谁先回用谁。

开着 TUN 时就会这样：

| 网卡 | DNS | 结果 |
|---|---|---|
| Clash TUN | `1.1.1.1` | 走代理，正确 |
| **物理网卡（WLAN）** | **路由器下发的运营商 DNS** | **泄露** |

典型症状：检测页上一半 `<Google CDN 段>.x`（Google，正确）、一半 `<某省级电信段>.x`（某省级电信，泄露）。

### 本程序怎么修

不是只改「第一个有网关的网卡」—— TUN 起来后 Clash 的虚拟网卡也符合条件，
而且排在最前面，`1.1.1.1` 会被写到 Clash 自己的网卡上，物理网卡照旧。

改成找出**所有真正对外的物理网卡**：

```
排除 NetworkInterfaceType.Tunnel
排除名字里带 Clash / Mihomo / Meta / TUN 的
排除只有 198.18.x.x 地址的（fake-ip 网段）
排除没有上行网关的（Hyper-V 交换机、Docker、VMware 内部网络）
必须有至少一个真实 IPv4
```

然后对**每一个**都设 `1.1.1.1` / `8.8.8.8`。

### 自检验证

`--selftest` 会直接检查这一点：

```
[7] 一致性检查
  TUN 配置:     开启
  TUN 网卡:     Clash Plus
  [!]  WLAN 的 DNS 还是 223.5.5.5, 119.29.29.29
      —— 物理网卡仍在问路由器/运营商，检测页会报中国大陆 DNS 泄露
  [!]  解决办法：以管理员身份运行本程序，重新切一次「全局 TUN 模式」
```

### 独立的 DNS 自测工具

仓库里还有 `test-dns-leak.ps1` —— 不依赖任何第三方网站，纯本地检测：

```powershell
.\test-dns-leak.ps1        # 默认 5 轮
.\test-dns-leak.ps1 -Rounds 8
```

原理：生成随机子域名让系统去解析，权威 DNS 那边能看到是哪个递归解析器来问的，
再反查它的归属地。出现中国大陆解析器 = 泄露。

完整排查记录见 [docs/dns-leak-smhnr.md](docs/dns-leak-smhnr.md)。

---

## 显示的是国内 IP？先看这三行

如果你在全局 TUN 下，程序却显示中国大陆的 IP，**通常是 TUN 实际上没起来**，
不是探测错了。程序的「当前状态」会直接指出来：

```
TUN          配置已开启，但网卡未创建 —— 需要重启 Clash       ← 红字
出口 IP      203.0.113.77  CN City-A  Asia/Shanghai           ← 红字
             ⚠ 中国大陆，未走代理
```

日志里还会给出完整判断：

```
[!] TUN 配置为开启，但系统里没有 TUN 网卡 —— Clash 内核没有加载新配置。
[!] 解决办法：重启 Clash，或在 Clash 界面里把 TUN 关掉再打开。
[!] TUN 关闭且系统代理未开启 —— 当前所有流量都是直连，出口 IP 显示本机真实地址。
[!] 出口 IP 属于中国大陆（City-A）—— 代理没有生效。
```

### 为什么会这样

Clash 的配置写在 `shared_preferences.json` 里，但**内核只在启动时读一次**。
如果脚本（或别的工具）在 Clash 已经运行之后改了配置，界面可能已经显示 TUN 开启，
内核却还是旧状态 —— 网卡根本没建出来。

这种「配置说开着、实际没开」的状态最容易骗人，所以程序把它单独标出来。

### 怎么修

按顺序试：

1. **在 Clash 界面里把 TUN 关掉再打开**（最快，不用重启）
2. **完全退出 Clash 再重新打开** —— 让内核重新读配置
3. 如果 Clash 是以管理员身份运行的，而本程序不是，程序会提示
   「有进程结束不掉（权限不足）」，这时手动重启 Clash 即可

修好后点「刷新状态」，`TUN` 那行应该变成绿色的 `开启 (Clash Plus)`，
出口 IP 也会跟着变成节点所在国家。

### 排查用的三个数字

程序判断「有没有走代理」看的是这三项，你可以在「诊断」按钮的输出里看到：

| 检查项 | 正常时 | 异常时 |
|---|---|---|
| TUN 配置 | 开启 | 开启 |
| TUN 网卡 | 存在 | **不存在** ← 问题在这 |
| 系统代理 | 开或关都行 | 关 |

三项同时对不上，就是真的直连了。

---

## 常见问题

### 提示「取不到出口 IP」然后一直循环

脚本会依次试 7 个 IP 源和 6 个地理源，都是免费公共 API，查太频繁会返回 429 限流。

v1.0.1 之前，所有源都失败时脚本只打印一句警告就继续执行 ——
`Set-SystemTimezone` 收到 `$null` 静默跳过、语言步骤找不到国家也静默跳过，
看起来像是"什么都没做"，于是用户反复重试。

现在会**停下来问你怎么办**：

```
  [1]  重试（网络可能只是抖了一下）
  [2]  跳过时区和语言，只改 DNS/TUN
  [3]  手动指定国家，例如日本
  [4]  退出
```

如果只想要 DNS 修复、不在乎时区和语言，用 `-NoTimezone -NoLang` ——
这条路径完全不需要任何网络查询。

### 持续巡查是什么

按设定间隔（30 秒 ~ 15 分钟）检查关键状态，发现「应该正常但其实不正常」就报警：

- TUN 配置说开启，网卡却不存在
- TUN 和系统代理都关了（完全直连）
- 出口 IP 变成中国大陆
- 系统时区和出口时区不一致
- 浏览器语言和出口国家不一致

**只报告，不自动改配置** —— 避免它半夜自己动你的设置。
同样的告警只写一次日志，不会每分钟刷屏。

---

### 单项还原怎么用

改错了想单独回滚某一样，不用跑整个流程。日志区上方有四个独立按钮：

| 按钮 | 作用 | 需要管理员 |
|---|---|---|
| 时区→北京 | 系统时区恢复 UTC+8 | 是 |
| 语言→系统 | 浏览器语言恢复跟随系统 | 否 |
| WebRTC 关闭 | 移除 WebRTC 策略 | 是 |
| DNS→国内 | Clash DNS 改回 `223.5.5.5` | 否 |

每项都会先确认再执行，其它设置不受影响。

> **v4.8.0 删掉了「关 TUN」和「关系统代理」两个按钮。** 它们和主按钮区的
> 「本地直连模式」功能重叠（那个本来就是关 TUN + 关系统代理 + 国内 DNS 一整套），
> 单独留着两个只关一半的按钮反而容易点错 —— 点了「关 TUN」但系统代理还开着，
> 状态更乱。要回滚到直连，直接用「本地直连模式」。

---

### 出口 IP 能隐藏吗

能。界面右上角的 `隐藏` 按钮会把 IP 打码成 `***.***.***.***`，只保留国家、
城市、时区。设置会持久化，日志和自检输出也会一起打码。

---

### TUN 开了但上不了网

1. **换 gvisor 栈**（已经是默认）
2. 检查杀软：火绒 / 360 / 卡巴斯基的「网络防护」会拦截 TUN
3. 检查有没有 VPN 客户端的 LSP 劫持：
   ```powershell
   netsh winsock show catalog | Select-String 'Layered Chain'
   ```

### 时区没改

需要管理员权限。右键 exe（或 `start.cmd`）→ 以管理员身份运行。
界面右下角也有「以管理员身份重启」按钮。

### 浏览器语言没变

浏览器必须**完全关闭**（含托盘）后才生效。脚本会自动关，失败时会提示。

Chrome 的界面语言可能会覆盖它 —— 用「界面保持中文」选项只改 HTTP 头。

### 重启后 TUN 不自动开

这是多数 Clash 客户端的通用行为，需要手动点「TUN 模式」。

### 双击 start.cmd 窗口一闪而过

如果改过脚本内容，检查：

- `.cmd` 必须是 **CRLF** 换行
- `.cmd` 里**不能有中文**（中文都在 `menu_text.ps1` 里由 PowerShell 输出）
- 不能有 UTF-8 BOM

原因：`cmd.exe` 双击启动时用系统代码页（中文系统是 GBK）读批处理文件，
UTF-8 中文会乱码甚至语法错误，窗口直接闪退。

---

## 文件说明

| 文件 | 说明 |
|---|---|
| `ClashSwitch.exe` | **图形界面**（Release 下载，或用 `build.ps1` 自行编译） |
| `src/ClashSwitch.cs` | GUI 源码（C# WinForms，单文件） |
| `build.ps1` | 编译脚本，用 Windows 自带的 `csc.exe`，无需安装任何东西 |
| `assets/icon.ico` | 图标（由 `build.ps1` 首次编译时生成） |
| `start.cmd` | 命令行版菜单入口（纯 ASCII） |
| `menu_text.ps1` | 中文菜单文案 |
| `clash_switch.ps1` | 命令行版主脚本 |
| `install.ps1` | 一行安装脚本 |
| `docs/screenshot.png` | 界面截图 |
| `docs/tooltip.png` | 悬浮说明截图 |
| `docs/diagnose.png` | 故障诊断截图 |
| `docs/dns-leak-smhnr.md` | SMHNR 导致的 DNS 泄露排查记录 |
| `test-dns-leak.ps1` | 独立的 DNS 泄露自测工具（纯本地） |
| `test-dns-leak.bat` | 上面那个的快捷入口 |
| `tools/dns-leak-test.py` | Python 版 DNS 实测（复刻网页机制，不需要 .NET） |
| `TUTORIAL.md` | 完整使用教程（软件内也内置了一份） |
| `docs/ipv6-why-disable.md` | 为什么要关 IPv6（软件内也内置了一份） |
| `docs/chain-proxy-us.md` | 链式代理配置：怎么稳定到达美国出口 |
| `docs/lessons.md` | 开发经验总结：踩过的坑和验证过的方法 |
| `downloads/README.md` | 客户端下载指引（只给官网链接，不再分发安装包） |

---

## 自行编译

需要 .NET Framework 4.x（Windows 10/11 自带，无需安装）。

```powershell
.\build.ps1          # 输出 dist\ClashSwitch.exe
.\build.ps1 -Run     # 编译完直接运行
```

编译器用的是 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`。

### 改完必须先跑回归

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\regress.ps1
powershell ... -File tools\regress.ps1 -Fast     # 时间紧时的加速版
powershell ... -File tools\regress.ps1 -SkipUi   # 跳过 40 秒卡顿测量
```

**`exit=0` 才能提交。** 九组检查，每一项对应一次真实事故：

| # | 检查 | 防的是什么 |
|---|---|---|
| 1 | 版本号三处一致 + exe 自报 | 升版本脚本静默失败，exe 属性停在旧号 |
| 2 | CLI 冒烟 `--version` / `--lang-status` / `--ip-risk` | 无控制台环境下 `Console.OutputEncoding` 抛异常直接崩进程 |
| 3 | `RemoveJsonStr` 六分支 + 「绝不写空串」 | 浏览器语言改不回来 |
| 4 | 单实例 / 提权交接 / 强制接管 | 点了「以管理员身份重启」，两个进程都没了 |
| 5 | 圆角区域 == 客户区、无控件溢出 | 窗口拖拽缩放出问题 |
| 6 | 40 秒内无 >300ms 的 UI 未响应 | 心跳把重活放在 UI 线程上，界面卡 |
| 7 | 脱敏扫描 12 个模式 + 7 个输出文件 | 真实 IP / 账号信息泄漏 |
| 8 | settings `schema_version` = 1 | 设置文件版本不兼容时读错语义 |
| 9 | 快照采集稳定 + 危险检测有效 | 改 A 把 B 弄坏，没有任何机器判据发现 |

判据一律是**失败条件**，不是「能不能跑」。
为什么这么定，见 [docs/lessons.md](docs/lessons.md) 第十章。

### 环境快照：改代码前先存一份

这一条是本项目**唯一能发现「改 A 弄坏 B」的机制** ——
最近八个版本里有两个是在修上一轮引入的回归，而当时没有任何判据告诉我。

```powershell
# 改代码之前
ClashSwitch.exe --snapshot save

# 改完、编译、部署之后
ClashSwitch.exe --snapshot diff
```

退出码：`0` 无变化 / `2` 有变化 / `3` **有危险变化**。

报告分四级 —— 不是所有变化都是坏的：

| 级别 | 例子 |
|---|---|
| `[危险]` | TUN 从有到无、DNS 从加密变国内、系统代理掉了 |
| `[变化]` | 主题改了、某个设置项变了 |
| `[变好]` | DNS 从国内变加密、TUN 从无到有 |
| `[新增]` / `[消失]` | 字段本身增删 —— 通常意味着代码改了快照结构 |

**出口 IP 默认不参与比较**（它本来就会变，每次都红等于没告警）。
要一起比就加 `--exit`。

快照文件是纯文本、IP 已打码，可以安全贴到 issue 里。
存放位置：`%LOCALAPPDATA%\ClashSwitch\snapshot-baseline.txt`（可用参数覆盖）。

### 升版本号用脚本，别手改

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\bump.ps1 4.9.4
```

源码常量 + `build.ps1` 两处必须同步，脚本会读回来校验 ——
手改漏一处，exe 的文件版本属性就会和程序自报的版本对不上。

### 发版用一条命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\release.ps1 v4.9.6
```

它会依次做：

1. 校验 exe 存在、源码版本号 == tag、**`docs/releases/<tag>.md` 存在且够长**
2. 跑完整回归（失败就不发）
3. 打包 zip + **解压后逐文件复查脱敏**（zip 是唯一真会发出去的东西）
4. 打 tag、建 Release（`--notes-file` 用项目里那份）
5. 清掉 `%TEMP%` 下的临时文件

**发版说明写在 [`docs/releases/`](docs/releases/)，不是临时目录。**
以前是 `%TEMP%\rn495.md`，发完就留在那儿没人管 —— 一次会话攒了 42 个文件，
而且本地一份存档都没有，查旧版本改动只能上 GitHub 翻。

---

## 备份与回滚

每次修改前自动备份：

```
%APPDATA%\<Clash 目录>\shared_preferences.json.bak-<时间戳>
%LOCALAPPDATA%\...\Preferences.bak
```

回滚：把 `.bak` 文件复制回去，重启对应程序。

---

## 许可证

[MIT](LICENSE)

## 免责声明

本工具会修改系统时区、网卡设置和浏览器配置。每次修改前都会备份，但**请自行承担风险**。
本项目不提供、不销售、也不推荐任何代理服务。