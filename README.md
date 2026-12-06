# Clash 一键切换

修复 Clash 的 DNS 泄露，并把系统时区、浏览器语言自动对齐到代理出口所在地。

**中文** | [English](README.en.md)

[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D4?logo=windows&logoColor=white)](#)
[![.NET](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4?logo=dotnet&logoColor=white)](#)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Release](https://img.shields.io/github/v/release/Axieyun/clash-switch?label=release)](https://github.com/Axieyun/clash-switch/releases/latest)

![界面截图](docs/screenshot.png)

---

## 它解决什么问题

梯子能用，流量也走了代理，但还有三件事在暴露你：

| 问题 | 表现 |
|---|---|
| **DNS 还在泄露** | 运营商知道你访问的每一个域名 |
| **时区对不上** | 网站看到你的 IP 在日本，系统时区却是北京 |
| **语言对不上** | IP 是韩国，网站却按中文给你返回内容 |

本工具一键处理这三件事。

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

实测：从江苏移动发往 `1.1.1.1` 的明文 UDP 查询，被抢答成 `183.207.113.105`。
所以配置看起来完全正确，泄露报告里仍会出现中国移动的解析器。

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

### 4. 网卡 IPv6 必须关闭

AAAA 查询走 IPv6，而很多分流规则只处理 IPv4，DNS 就绕过了代理。

### 5. Clash 的配置有两处，都得改

```
%APPDATA%\<客户端目录>\
├── shared_preferences.json    真正的源头（overrideDns=true 时生效）
├── profiles\<id>.yaml         订阅原文（overrideDns=false 时生效）
└── config.yaml                生成物！手改无效，每次启动被重写
```

**订阅会自动同步并覆盖 profile**，所以脚本两处都写。

### 6. 以管理员启动的 Clash 会随脚本退出而被杀

`Start-Process` 启动的子进程会跟随父进程退出。脚本用 `explorer.exe` 代启，
让它脱离脚本的进程树。

### 7. 浏览器语言存在 JSON 里，注册表无效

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

> 例：当前出口 `39.115.25.172 KR Seoul`，自检输出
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
  [OK] 39.115.25.172  KR Seoul  Asia/Seoul  [ipwho.is]

[4] 时区映射
  [OK] Asia/Seoul → Korea Standard Time

[5] 语言映射
  [OK] KR → ko

=== 自检完成，失败项: 0 ===
```

---

## 显示的是国内 IP？先看这三行

如果你在全局 TUN 下，程序却显示中国大陆的 IP，**通常是 TUN 实际上没起来**，
不是探测错了。程序的「当前状态」会直接指出来：

```
TUN          配置已开启，但网卡未创建 —— 需要重启 Clash       ← 红字
出口 IP      112.24.141.128  CN Wuxi  Asia/Shanghai           ← 红字
             ⚠ 中国大陆，未走代理
```

日志里还会给出完整判断：

```
[!] TUN 配置为开启，但系统里没有 TUN 网卡 —— Clash 内核没有加载新配置。
[!] 解决办法：重启 Clash，或在 Clash 界面里把 TUN 关掉再打开。
[!] TUN 关闭且系统代理未开启 —— 当前所有流量都是直连，出口 IP 显示本机真实地址。
[!] 出口 IP 属于中国大陆（Wuxi）—— 代理没有生效。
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

---

## 自行编译

需要 .NET Framework 4.x（Windows 10/11 自带，无需安装）。

```powershell
.\build.ps1          # 输出 dist\ClashSwitch.exe
.\build.ps1 -Run     # 编译完直接运行
```

编译器用的是 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`。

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
