# 这次会话的经验总结

> 2026-12-07 ~ 12-09，从 v1.5.0 到 v4.1.0，一共 20 个版本。
>
> 这份文档只记录**真正踩过的坑**和**验证过的方法**，不写正确的废话。

---

## 一、最重要的一条：修两次不好，立刻换方向

### 事实

出口探测卡顿，我修了**四个版本**：

| 版本 | 尝试 | 实际结果 |
|---|---|---|
| v3.0.1 | 给各层加时间预算 | 仍有 37 秒 |
| v3.0.2 | `HttpWebRequest` → `Task` 硬超时 | 治了 DNS，但进程退不掉（78 秒）|
| v3.0.3 | 关 `KeepAlive` + 限制连接池 | 仍 62.9 秒 |
| **v4.0.0** | **放弃 .NET，改用 `curl.exe`** | **8.4 秒 ✓** |

前三次全在「如何更好地包装超时」这个方向上打转。

### 真正解决问题的那一步

写了一个最小对比程序，同一个 URL、同一个时刻：

```
claude.ai/cdn-cgi/trace

curl.exe          1.4 秒   OK
.NET HttpClient  30.6 秒   卡住
```

**这个对比实验一出，方向就变了** —— 问题不在超时控制，而在 .NET 本身。

### 结论（可复用的规则）

> **同一个问题修了两次还没好，就不要再加固同一个方向。
> 去写一个最小复现，然后对比一个「已知能工作」的实现。**

「已知能工作的实现」可以是：curl、浏览器、另一个库、另一个版本、手工操作。

---

## 二、这个项目具体的技术坑（可复用）

### 2.1 .NET Framework 的 `Timeout` 不覆盖 DNS 解析

```csharp
req.Timeout = 8000;          // 实际跑 30576ms
client.Timeout = 3000ms;     // 实际跑 30702ms
```

两个 API 都是「连上之后才计时」。DNS 卡住时完全失效。

**更狠的是**：包 `Thread` / `Environment.Exit` 也没用 ——
卡在系统 DNS 调用里，CLR 无法中断，`Environment.Exit` 都不能立即退出进程。

**这排除了所有「包装超时」的方案。**

### 2.2 Clash 的 fake-ip 会让 .NET 的 HTTP 栈卡死

`claude.ai` 被解析成 `198.18.0.38`（fake-ip 假地址）。

.NET 连这个假 IP 会卡 30 秒，curl 走 WinHTTP/OpenSSL 只要 1.4 秒。

**Windows 上凡是走 Clash fake-ip 的自动化工具，优先用 `curl.exe` 而不是 .NET HTTP。**

### 2.3 Clash Plus 的 UI 会覆盖某些配置项

实测对比（12-09）：

| 配置项 | 改成目标值后 60 秒 |
|---|---|
| `ipv6` | ✓ 保持 |
| `tun.enable` | ✓ 保持 |
| `tun.stack` | ✓ 保持 |
| **`dns.nameserver`** | **✗ 5 秒后被改回** |

`dns.nameserver` 有双向绑定，改什么都会被覆盖。
而且真正生效的是 `config.yaml` 里的 `nameserver`（那个是对的），
`patchClashConfig` 里只是 UI 偏好记录。

**结论：不要碰 DNS 字段。改了只是让 UI 好看 5 秒，反而和 Clash 打架。**

### 2.4 窗口最小化后 `Bounds` 变成 `-32000`

```
最小化后:  X=-32000, Y=-32000, 199x34
Hide() 后: WindowState 仍是 Minimized，Bounds 还是 -32000
设 Normal + Show(): Workshop 仍是 Minimized，窗口在屏幕外「显示」
```

`Show()` 会恢复上一次的 `WindowState`，所以**必须先 Show 再设状态**。

### 2.5 `Label` 的 `AutoEllipsis = true` 会裁掉首字符

```
AutoEllipsis=true   → "D:\Clash" 显示成 ">:\Clash"   首字符被裁
AutoEllipsis=false  → "D:\Clash"                     正常
```

Label 内部用 GDI 度量时把字形左侧 bearing 算成负数。

**这个坑我改了三次才找到** —— 前两次都在猜（先是改用自绘 + `NoPadding`，结果更糟；又误删了别的类）。

最后靠一个三行对比测试（同一个 Text 三种设置并排渲染）才定位到。

### 2.6 Windows 会「智能多网卡并发查询」（SMHNR）

多个网卡时，同一个域名**同时问所有网卡的 DNS**，谁先回用谁。

开着 TUN 时：Clash 的网卡走 `1.1.1.1`（正常），
**物理网卡还在用路由器下发的运营商 DNS** —— 这就是泄露源。

**只看「配置对不对」永远查不出来，必须实测「解析器 IP 归属地」。**

### 2.7 同一个 IP，不同 GeoIP 库判出不同国家

```
同一个 IPv6 2406:da14:6d9:7d00:...
  ipwho.is      → Japan / Tokyo
  ip.net.coffee → South Korea / Incheon
```

两边都没错，只是库不同。

**争议时以「服务方自己用什么」为准** —— Claude 在后面接 Cloudflare，
所以 `claude.ai/cdn-cgi/trace` 的 `loc` 字段最权威。

### 2.8 `new Random()` 在 .NET Framework 里同毫秒会得同值

种子是 `Environment.TickCount`，精度约 15ms。

生成 token / 挑端口时，短时间连续调用会得到完全相同的值。

**用 `RNGCryptoServiceProvider`，或者 `new Random(Guid.NewGuid().GetHashCode())`。**

---

## 三、方法论上的坑

### 3.1 「逐项修改」会互相覆盖

AutoHeal 第一版：每个问题单独调一次 `ClashConfig.Mutate`。

```
Mutate = 读文件 → 改自己的键 → 写回
```

三项同时坏时**一个都没修好**：
后一次读到的可能是前一次还没落盘的旧内容。
而且 `tun.enable` 和 `tun.stack` 在同一个对象里，两次独立写入会打断彼此。

**改成：先收集所有待修项，再一次 Mutate 全改。**

### 3.2 用「要修的东西」当判断依据 = 死局

```csharp
// 想只在 proxy 模式下修复
if (snapshot.Mode == SwitchMode.Proxy) { 修复(); }

// 但 Mode 是靠 TunConfigEnabled 算的
Mode = st.TunConfigEnabled ? Proxy : Local;

// 于是：
tun.enable=false → Mode=Local → 跳过修复 → 永远修不好
```

**判断依据必须独立于要修的对象。**
改成看「用户上次主动切到哪个模式」（记录意图，不受状态影响）。

**这个坑我踩了两次** —— 第三次在启动时又用 `TunConfigEnabled` 初始化了一次。

### 3.3 只在「正常路径」测试，等于没测

性能问题只在两种场景暴露：

- **换目录后首次运行**（进程状态干净）
- **网络断开时**（失败路径）

正常路径跑 100 次都是 5 秒，看不出 78 秒的长尾。

**测长尾要专门制造：新目录、断网、代理指向黑洞端口、配置文件改坏。**

### 3.4 用户说「坏了」，先证明不是自己改坏的

用户报「梯子 not init」时，我做的是：

1. 配置文件完整性（JSON 能否解析、关键键在不在）
2. 有没有我留下的 `.tmp-*` 残留
3. 备份文件能否回滚
4. 进程 / 端口状态

**结论：配置完好，不是我改的。** 是 Clash 自己的 UI 状态和内核配置不同步。

**如果跳过这步直接改代码，很可能把好的改坏。**

### 3.5 「配置文件对」≠「行为对」

DNS 配置写着 `1.1.1.1`，实际仍有 **13 个某运营商南京的解析器**在应答。

原因可能是：
- Windows SMHNR 多网卡并发
- Clash 内核没重载
- 上游 DNS 本身是国内的

**所以检测必须是「实际发请求看结果」，不能只看配置文件。**

---

## 四、我做错的地方

| 错误 | 后果 | 应该怎么做 |
|---|---|---|
| 性能问题在同一方向修了 3 次 | 浪费 3 个版本 | 修两次不好就换方向 |
| Label 裁字靠猜着改代码 | 改坏 `Rounded`、改坏 `MainForm.cs` | 先写隔离测试 |
| 假设 `HttpClient.Timeout` 覆盖 DNS | 白改一版 | 先验证假设再改代码 |
| AutoHeal 逐项 Mutate | 三项同时坏时全不修 | 先想清楚「多次写同一文件」的后果 |
| 一开始只测正常路径 | 长尾问题漏到发版后 | 专门测失败路径 |
| 说「可以删一半代码」的预期管理 | 最后 8303→8841，没做到 | 一开始就说清「行数不是目标」 |

---

## 五、做对的地方

**1. 那个 curl vs .NET 的对比实验**
是整个性能问题的转折点。成本 5 分钟，价值 3 个版本。

**2. 隔离测试定位 Label 问题**
三行并排渲染，一眼看出 `AutoEllipsis` 是元凶。

**3. 每次都从 GitHub 下载发布版做端到端验证**
发现过「远程文件版本号没更新」这种只在发布后才有的问题。

**4. 用户报 bug 时先证明不是自己改坏的**
避免了在好的代码上乱改。

**5. 明确说「删一半做不到」并解释原因**
而不是硬砍出问题代码。

**6. 每个修复都记录实测数据**
比如「v3.0.1 仍有 37 秒 / v3.0.2 78 秒 / v4.0.0 8.4 秒」——
后来回头看，这个表直接指出了方向错了。

---

## 六、环境与工具链的坑

### 6.1 `git push` 在这个网络环境会卡死

- SSH 挂 10~20 分钟无响应
- 杀进程重试还是卡
- 会积压 4 个 `git` 进程

**解法**：用 GitHub Contents API 逐个 PUT 文件（`tools/gh-upload.py`）。

副作用：本地 git 历史会分叉，之后 `git push` 报 `non-fast-forward`。
**这是正常的，继续用 API 推就行。**

### 6.2 C# 5 的限制（用 `csc.exe` 编译 .NET Framework 4.x）

不能用：`=>` 表达式体成员、`?.`、`out var`、`$"..."`、数字分隔符 `30_000`、`nameof`

**每次写新代码都要提醒自己。**

### 6.3 PowerShell 的转义地狱

- here-string 会吞反斜杠
- 正则里的 `"` 和 `` ` `` 要层层转义
- 多行 commit message 会被当成参数

**解法**：复杂内容写进文件，让脚本读文件；或用 Python 处理。

### 6.4 编译前必须先杀进程

```
error CS0016: 未能写入输出文件——另一个程序正在使用此文件
```

管理员权限跑的实例普通 `Stop-Process` 杀不掉，需要提权脚本。

### 6.5 `PrintWindow` 比 `CopyFromScreen` 可靠

`CopyFromScreen` 会被其他窗口遮挡，截到别的程序。

`PrintWindow(hwnd, hdc, 2)` 直接让窗口自己渲染，不受遮挡影响。

### 6.6 `RECT` 的字段是 `int`，算术要显式转换

```powershell
[int]$r.R - [int]$r.L        # 对
$r.R - $r.L                  # 报 op_Subtraction
```

---

## 七、一句话总结

> **修两次不好就换方向，怀疑自己之前先对比一个已知能工作的实现。**
>
> **只在正常路径测试，等于没测。**
>
> **用「要修的东西」当判断依据，一定会死局。**

---

## 附：本次会话版本时间线

| 版本 | 主要内容 | 关键教训 |
|---|---|---|
| v1.5.1 | 提权重启双实例 | Mutex 两次没用，最后用进程名+启动时间 |
| v1.6.0 | 合并 DNS 泄露修复（SMHNR） | 配置对 ≠ 行为对 |
| v1.6.1 | 窗口尺寸自适应 | 别写死 900，屏幕可能只有 824 |
| v1.6.2 | Label 裁字 | **改三次才找到，靠隔离测试** |
| v1.7.0 | 文档 + 安装包 | 版权风险要说清 |
| v1.8.0 | 实测 DNS 泄露 | 逆向页面 JS 得到的判定逻辑 |
| v1.9.0 | IP 风险画像 | 逆向 `claude-page.js` 找到 `/api/iprisk` |
| v1.9.1 | 多源容错 | 用户点出「别人的 API 挂了怎么办」|
| v2.0.0 | 内置教程 | 单文件分发要内置文档 |
| v2.0.1 | 最小化后无法恢复 | `-32000` + `Show()` 顺序 |
| v2.0.2 | Claude IPv6 出口 | 同 IP 不同库判不同国家 |
| v2.1.0 | IPv6 开关 | 三种粒度，最保守的往往最对 |
| v2.1.1 | 文档更新 | 功能加了文档要跟上 |
| v2.1.2 | 上传脚本加重试 | GitHub API 偶发断连 |
| v3.0.0 | 重构 + 19 个漏洞 | 5 套 JSON 实现合并成 1 套 |
| v3.0.1~3 | 性能：三次走错方向 | **修两次不好就该换方向** |
| **v4.0.0** | **改用 curl** | **对比实验找到真根因** |
| v4.1.0 | 巡查自动修复 | 逐项改互相覆盖、循环依赖死局 |
| v4.2.0 | 启动自检 | 慢操作必须并发 + 不 await |
| v4.3.0 | 出口探测提速 6 倍 | Tor 列表同步下载是瓶颈 |
| **v4.4.0** | **Scamalytics 交叉验证** | **读对方给的标签，别自己推数字** |

---

## 八、v4.4.0：抓第三方页面 / 截 GUI 窗口的新坑

### 8.1 抓别人的页面，读它给的标签，不要自己推数字

Scamalytics 的欺诈分 0~100，直觉是「分数分档」。实测：

| IP | 分数 | 页面标签 |
|---|---|---|
| 33 分（Tor 出口） | 33 | `Medium Risk` |
| 高危段 | 50 | `Medium Risk` |
| AWS 东京 | 5 | `Low Risk` |

50 分还是 Medium。**分档边界没有公开**，按分数切等级必然错。
正确做法：直接解析页面上那句 `Low Risk / Medium Risk / High Risk`；
分数只用于同等级内排序和兜底。

同一类坑：解析价格/状态/等级时，**永远优先读对方渲染出来的文字**，
而不是拿数字去套自己猜的阈值。

### 8.2 HTML 里 `<th>…</th><td>…</td>` 的懒匹配会跨行并吞

```python
re.compile(r'<th[^>]*>(.*?)</th>\s*<td[^>]*>(.*?)</td>', re.S)
```

看着没问题，实际把

```html
<th class="title">Operator</th></tr><tr><th>Hostname</th><td>ec2-…</td>
```

匹配成了一行，`key` 变成 `"Operator Hostname"`，真正的 `Hostname` 就丢了
（`.*?` 在 `re.S` 下会跨过 `</tr><tr>` 继续找 `</th>`）。

**正确写法：先按 `<tr>` 切块，每块里要求「恰好 1 个 `<th>` + 恰好 1 个 `<td>`」。**
分区标题行（`colspan` 只有 th 没有 td）自然被跳过，不用特殊处理。

### 8.3 页面里被 `<!-- -->` 注释掉的字段，是刻意的加值分层

Scamalytics 的 `Datacenter / VPN / Apple iCloud Relay / AWS IP / Google IP`
五行在 HTML 里是注释掉的（付费 API 才有）。
正则匹配不到注释里的内容不是 bug —— 别花时间「修」它，
也别把 `<!--` 去掉再解析（那就变成抓人家的付费数据了）。

### 8.4 `SendMessage` 遇上模态窗口会把脚本挂死

用 `SendMessage(hwnd, BM_CLICK)` 点一个会 `ShowDialog()` 的按钮：

- `SendMessage` 是**同步**的，要等对方消息处理函数返回
- 而那个函数要等模态窗口关掉才返回
- 结果：脚本卡在那里，实测 120 秒超时

**改成 `PostMessage`（异步投递）就好了。**
判据：点完按钮要截图/继续干活，一律用 `PostMessage`。

### 8.5 从隐藏的控制台启动 GUI 程序，窗口是看不见的

现象：`Start-Process ClashSwitch.exe` 之后进程活着、`EnumWindows` 找得到窗口、
`IsWindowVisible = False`、`PrintWindow` 截出来全白。

根因：Windows 的规则是「**进程第一次 `ShowWindow` 时，忽略传入的 nCmdShow，
改用 `STARTUPINFO.wShowWindow`**」。从没有可见控制台的会话（自动化 / 服务 / CI）
启动时，那个值是「隐藏」，于是窗体一出生就是隐藏的；
程序的 `Resize` 事件又把它当「最小化」收进了托盘。

绕法（按顺序试）：

1. `Start-Process -WindowStyle Maximized` —— 让 `STARTUPINFO` 变成「最大化」
2. 已经起来了就 `ShowWindow(hwnd, SW_SHOW)` + `SetForegroundWindow`
3. 截图必须用 `PrintWindow(hwnd, hdc, 2)`；**隐藏窗口截出来是全白**，
   所以先确认 `IsWindowVisible` 再截

配套脚本：`tools/shot.ps1`（主窗口）、`tools/shotany.ps1`（任意标题的窗口，比如教程弹窗）。

### 8.6 PowerShell 里 .NET API 不认 PowerShell 的当前目录

```powershell
cd E:\ai_agent\clash-switch
[IO.File]::ReadAllBytes("src\Tutorial.cs")     # 找不到文件！
```

`[IO.*]`、`[Diagnostics.*]` 这些走的是**进程**工作目录（pwsh 启动时的目录），
不是 `Set-Location` 之后的位置。`Get-Content` / `Test-Path` 才认 PowerShell 的当前位置。

要么用绝对路径，搞要么用 PowerShell 自己的 cmdlet。

### 8.7 交叉验证的「取更保守」原则

两个独立数据源结论不一致时怎么办？我们的选择是**取更保守的那个**，理由：

- 出口判错的代价（Claude 封号）远大于判过严的代价（多切一次线路）
- 但**不能只报告保守结论** —— 必须把「哪个源说了什么、为什么升级」逐条列出来，
  否则用户看到「极高风险」却不知道依据，反而会怀疑程序在瞎报

所以输出是三行：源 A、源 B、交叉验证 + 分歧明细。
`192.0.2.61` 的实测：ip-api 说「VPN/代理」，Scamalytics 说「Tor 出口 + 两个黑名单」，
综合「极高」—— 单看本地规则根本判不出是 Tor，这才是加第二个源的意义。
