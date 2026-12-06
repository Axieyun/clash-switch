# Clash 一键切换（全局 TUN / 本地直连）

自动对齐 **DNS 防泄露** + **系统时区** + **浏览器语言** 到代理出口所在地。

支持 Clash Plus / Clash Verge / Clash for Windows / Mihomo Party 等 mihomo 内核客户端。

---

## 快速开始

1. **右键 `start.cmd` → 以管理员身份运行**（不改时区的话直接双击也行）
2. 按数字选择

```
  [1]  全局 TUN 模式
         零国内 DNS（全 IP 型 DoT，无泄露）
         TUN + gvisor（绕开杀软 WFP 拦截）
         系统时区自动对齐代理出口
         浏览器语言自动对齐出口国家

  [2]  本地直连模式
         TUN 关闭，走系统代理
         国内 DNS（解析最快）
         系统时区恢复北京
         浏览器语言恢复中文

  [3]  只刷新状态

  [4]  全局 TUN 模式（浏览器界面保持中文）
         只改 Accept-Language 头，浏览器界面文案不变

  [0]  退出
```

---

## 它到底做了什么

切到 **[1] 全局 TUN** 时，脚本按 5 步执行：

```
[1/5] 探测代理出口      查 IP → 国家 → 城市 → 时区
[2/5] 写 Clash 配置     零国内 DNS + TUN + gvisor 栈
[3/5] 系统设置          网卡 DNS / 关闭 IPv6 / 系统时区
[4/5] 浏览器语言        Accept-Language / 界面语言
[5/5] 重启 Clash        并等待 TUN 恢复
```

| 项目 | proxy 模式 | local 模式 |
|---|---|---|
| TUN | 开启，`stack: gvisor` | 关闭 |
| `auto-route` | `true` | — |
| DNS | `tls://1.1.1.1` `8.8.8.8` `1.0.0.1` `8.8.4.4` | `223.5.5.5` `119.29.29.29` |
| 网卡 DNS | `1.1.1.1, 8.8.8.8` | `223.5.5.5, 119.29.29.29` |
| 网卡 IPv6 | 关闭 | 恢复 |
| **系统时区** | **对齐代理出口** | **北京 UTC+8** |
| **浏览器语言** | **对齐出口国家** | **跟随系统（中文）** |

---

## 为什么这么做（每条都对应一个实测过的坑）

### 1. DNS 必须用 **IP 型** 加密协议

```
x  https://dns.cloudflare.com/dns-query     <- 域名型，要先解析它自己
x  https://doh.pub/dns-query                <- 域名型 + 国内服务器
v  tls://1.1.1.1                            <- IP 型，直接建 TLS
```

域名型 DoH 需要先做一次**明文查询**来解析自己的域名，而那次明文查询在国内会被运营商劫持。
实测：发往 `1.1.1.1` 的明文 UDP 被江苏移动抢答成 `183.207.113.105`。

IP 型 DoT 直接连 IP，**没有任何可被劫持的环节**。

### 2. TUN 栈必须是 `gvisor`

```
system / mixed  ->  数据走 Windows TCP/IP 栈 -> 杀软 WFP 驱动拦截 -> 全断
gvisor          ->  用户态协议栈，绕开 WFP                        -> 正常
```

实测（火绒安全）：`mixed` 时 TUN 网卡 Up、路由正确、DNS 是 fake-ip，但**收发统计恒为 0**，所有连接超时。换 `gvisor` 后立刻正常。

如果你用的是其他杀软（360、卡巴斯基等）且 TUN 连不上，先试这个。

### 3. 网卡 DNS 填 `1.1.1.1`，**不能填 `127.0.0.1`**

```
x  127.0.0.1   -> 回环不走 TUN，被 ICS（Internet Connection Sharing）在 53 端口接住
                  ICS 再转发到运营商 DNS -> 泄露
v  1.1.1.1     -> 发往它的 53 端口流量走 TUN，被 dns-hijack 劫持到 Clash
```

### 4. 网卡 IPv6 必须关

AAAA 查询走 IPv6，很多规则只处理 IPv4，导致 DNS 绕过代理。

### 5. Clash 配置有两处，都要改

```
%APPDATA%\<Clash 客户端目录>\
├── shared_preferences.json    <- 真正的配置源头（overrideDns=true 时生效）
└── profiles\<id>.yaml         <- 订阅原文（overrideDns=false 时生效）
└── config.yaml                <- 生成物！手改无效，每次启动被重写
```

**订阅会自动同步覆盖 profile**，所以脚本两处都改。

### 6. 管理员权限下启动的 Clash 会随脚本退出而被杀

`Start-Process` 启动的子进程会跟随父进程退出。脚本用 `explorer.exe` 代启，让它脱离脚本的进程树。

### 7. 浏览器语言存在 JSON 里，注册表无效

实测：写 `HKCU\Software\Google\Chrome\intl.accept_languages` **Chrome 完全忽略**。

真正的位置：
```
%LOCALAPPDATA%\Google\Chrome\User Data\Default\Preferences
  intl.accept_languages     <- HTTP Accept-Language 来源
  intl.selected_languages   <- 必须同步

%LOCALAPPDATA%\Google\Chrome\User Data\Local State
  intl.app_locale           <- 界面语言，决定 navigator.language
```

且 `accept_languages` **不能手写 q 值**（浏览器自己算）：
```
x  "ja,ja-JP;q=0.9,en;q=0.8"  -> 头里变成 ja,ja-JP;q=0.9;q=0.9,...
v  "ja,en-US,en"              -> 头里变成 ja,en-US;q=0.9,en;q=0.8
```

---

## 地区支持

### 时区：170 条映射

覆盖亚洲 / 欧洲 / 美洲 / 大洋洲 / 非洲主要代理节点地区。

```
亚洲   日本 韩国 中国 香港 澳门 台湾 蒙古 新加坡 马来 泰国 越南
       印尼 菲律宾 文莱 柬埔寨 老挝 缅甸 印度 巴基斯坦 孟加拉
       斯里兰卡 尼泊尔 不丹 马尔代夫 阿富汗 哈萨克 乌兹别克
       吉尔吉斯 塔吉克 土库曼 阿联酋 沙特 卡塔尔 科威特 巴林
       阿曼 伊拉克 约旦 黎巴嫩 叙利亚 也门 巴勒斯坦 以色列
       土耳其 伊朗 格鲁吉亚 亚美尼亚 阿塞拜疆 俄罗斯各时区

欧洲   英国 爱尔兰 法国 德国 奥地利 瑞士 列支敦士登 荷兰 比利时
       卢森堡 西班牙 葡萄牙 意大利 马耳他 希腊 塞浦路斯 瑞典
       挪威 丹麦 芬兰 冰岛 波兰 捷克 斯洛伐克 匈牙利 罗马尼亚
       保加利亚 克罗地亚 斯洛文尼亚 塞尔维亚 波黑 黑山 北马其顿
       阿尔巴尼亚 俄罗斯 乌克兰 白俄罗斯 摩尔多瓦 立陶宛 拉脱维亚
       爱沙尼亚

美洲   美国（四时区）加拿大 墨西哥 危地马拉 哥斯达黎加 巴拿马
       古巴 多米尼加 波多黎各 洪都拉斯 萨尔瓦多 尼加拉瓜 伯利兹
       牙买加 特立尼达 海地 巴西 阿根廷 智利 哥伦比亚 秘鲁
       委内瑞拉 厄瓜多尔 玻利维亚 巴拉圭 乌拉圭 圭亚那 苏里南

大洋洲 澳大利亚（五时区）新西兰 斐济 巴新 关岛 新喀里多尼亚
       萨摩亚 汤加

非洲   南非 埃及 尼日利亚 肯尼亚 埃塞俄比亚 加纳 坦桑尼亚 乌干达
       摩洛哥 阿尔及利亚 突尼斯 利比亚 塞内加尔 科特迪瓦 喀麦隆
       毛里求斯 马达加斯加
```

**三层兜底**：内置映射 → .NET 直接识别 IANA（Win11/.NET 6+）→ 保持原样并提示。

### 语言：143 条映射

出口国家 → 当地主流语言（按「最通用」选，不堆砌全部官方语言）。

```
JP -> ja    KR -> ko    CN -> zh-CN   HK -> zh-HK   TW -> zh-TW
SG -> en-SG MY -> ms    TH -> th      VN -> vi     ID -> id
DE -> de    FR -> fr    NL -> nl      ES -> es     IT -> it
GB -> en-GB US -> en-US CA -> en-CA   AU -> en-AU  BR -> pt-BR
RU -> ru    TR -> tr    AE -> ar      IL -> he     IN -> en-IN
...（共 143 个）
```

换节点后重跑 `[1]` 就自动跟随。

---

## 命令行用法

```powershell
# 看状态
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Status

# 全局 TUN
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Mode proxy

# 本地直连
powershell -ExecutionPolicy Bypass -File clash_switch.ps1 -Mode local

# 可选参数
-NoTimezone        不改系统时区
-NoLang            不改浏览器语言
-LangHttpOnly      只改 HTTP 头，浏览器界面保持中文
-Lang ja           手动指定语言
-NoRestart         不重启 Clash
-ClashExe <路径>    手动指定 Clash 程序
```

---

## 路径自动探测

脚本会自动找 Clash 程序和配置目录，**不需要改任何路径**。

**Clash 程序**（按顺序）：
1. 运行中的进程
2. 常见安装位置（Clash Plus / Clash Verge / Clash for Windows / Mihomo Party）
3. 注册表卸载项

**配置目录**：
```
%APPDATA%\Clash Plus\Clash Plus
%APPDATA%\clash-verge
%APPDATA%\io.github.clash-verge-rev.clash-verge-rev
%APPDATA%\mihomo-party
%APPDATA%\Clash for Windows
~\.config\clash
```

找不到的话用 `-ClashExe` 手动指定。

---

## 验证方法

### DNS 有没有泄露

浏览器打开 <https://ip.net.coffee/dns/>，点**「深度测试」**（不是「快速测试」）。

看到「**未检测到 DNS 泄露**」且所有条目状态为「正确」就算通过。

### 语言对不对

浏览器打开 <https://httpbin.org/headers>，看 `Accept-Language`。

或在浏览器控制台：
```javascript
navigator.language      // 应该等于代理所在国家的语言
navigator.languages
```

### 时区对不对

```powershell
Get-TimeZone | Select Id, BaseUtcOffset
```

---

## 常见问题

### Q: 双击窗口一闪而过

如果改了脚本内容导致这个问题，检查：
- `.cmd` 文件必须是 **CRLF 换行**
- `.cmd` 文件里**不能有中文**（放 `menu_text.ps1`）
- 不能有 UTF-8 BOM

### Q: TUN 开了但上不了网

1. **换 gvisor 栈**（脚本默认已设）
2. 检查杀软：火绒/360/卡巴斯基的「网络防护」会拦截 TUN
3. 检查有没有 VPN 客户端的 LSP 劫持：`netsh winsock show catalog | Select-String 'Layered Chain'`

### Q: 时区没改

需要管理员权限。右键 `start.cmd` → 以管理员身份运行。

### Q: 浏览器语言没变

浏览器必须**完全关闭**（含托盘）后才会生效。脚本会自动关，但如果失败会提示。

也可能被 Chrome 界面语言覆盖 —— 用 `[4]` 模式（`-LangHttpOnly`）只改 HTTP 头，界面保持中文。

### Q: 重启后 TUN 不自动开

多数 Clash 客户端都是这个行为，需要手动点「TUN 模式」。

### Q: 提示「取不到出口 IP」然后一直循环

脚本会依次查询最多 7 个 IP 源和 6 个地理源，都是免费公共 API，查太频繁会返回
429 限流。

所有源都失败时，脚本现在会**停下来问你怎么办**，而不是静默继续：

```
  [1]  重试（网络可能只是抖了一下）
  [2]  跳过时区和语言，只改 DNS/TUN
         命令：clash_switch.ps1 -Mode proxy -NoTimezone -NoLang
  [3]  手动指定国家，例如日本：
         命令：clash_switch.ps1 -Mode proxy -ManualCountry JP
  [4]  退出
```

`-ManualCountry` 接受两位 ISO 国家代码（`JP` `KR` `US` `DE` `GB` ...）。
时区仍需要一次有效查询，但语言映射和国家显示会立刻生效。

如果只想要 DNS 修复、不在乎时区和语言，直接用 `-NoTimezone -NoLang` —— 
这条路径完全不需要网络查询。

---

## 文件说明

| 文件 | 用途 |
|---|---|
| `start.cmd` | 双击入口。纯 ASCII，只做流程控制 |
| `menu_text.ps1` | 中文菜单与提示文案 |
| `clash_switch.ps1` | 主脚本：DNS / TUN / 时区 / 语言 / 重启 |
| `README.md` | 本文档 |

**零依赖**：不需要 Python、不需要 Node.js，只要 Windows 自带的 PowerShell 5.1。

---

## 备份与回滚

脚本每次改配置前自动备份：

```
%APPDATA%\<Clash 目录>\shared_preferences.json.bak-<时间戳>
%LOCALAPPDATA%\...\Preferences.bak
```

回滚：把 `.bak` 文件复制回去，重启对应程序。