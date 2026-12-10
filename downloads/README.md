# 客户端下载

本目录放的是 **Clash 客户端的安装包备份**。

> [!WARNING]
> **这些不是本项目的产物，也不是本项目的作品。**
>
> ClashPlus 是第三方闭源商业软件（版权方：clashplus.io，`All rights reserved`）。
> 放在这里只是方便离线使用，**不代表本项目获得授权或为其背书**。
>
> 如果你想用最新版本、想拿到正式的技术支持、或者在意版权合规，
> **请直接从官网下载**（见下面「方式一」）。

---

## 两种选择

### 方式一：从官网下载（推荐）

**<https://clashplus.io>**

官网提供全平台版本，而且始终是最新版：

| 平台 | 下载链接 |
|---|---|
| **Windows x64** | <https://clashplus.io/ClashPlus-1.2.7-x64-setup.exe> |
| **macOS Intel** | <https://clashplus.io/ClashPlus-1.2.7-x64.dmg> |
| **macOS Apple Silicon** | <https://clashplus.io/ClashPlus-1.2.7-arm64.dmg> |
| **Android / 鸿蒙** | 见官网 Android 页 |
| **iOS** | App Store 搜索 `Clash Plus` |
| **Linux** | 见官网 Linux 页 |

**优点**

- 总是最新版（写这份文档时是 1.2.7）
- 来源可验证（HTTPS + 官网域名）
- 合规：官方渠道分发，不涉及再分发

**缺点**

- 需要能访问 clashplus.io（国内可能需要先有代理 —— 鸡生蛋问题）

### 方式二：用本目录的备份

```
downloads/ClashPlus-1.2.6-x64-setup.exe
```

| 项目 | 值 |
|---|---|
| 版本 | **1.2.6**（比官网低一个版本） |
| 大小 | 32.76 MB |
| SHA256 | `90727AAC49E6F26FE1DADFE4AE3B99AC856C4F8A2D4AD2B4F8E514F7D202BA44` |

**优点**

- 不需要先有代理就能拿到（适合「先装客户端才能连出去」的场景）
- 离线可用

**缺点 / 风险**

- **版本旧**：1.2.6 缺少 1.2.7 的修复
- **未签名**：Windows SmartScreen 会拦截，且无法验证真伪
- **版权**：这是第三方闭源软件，本仓库的再分发不构成授权

**下载后请校验哈希**：

```powershell
Get-FileHash .\ClashPlus-1.2.6-x64-setup.exe -Algorithm SHA256
# 应该输出 90727AAC49E6F26FE1DADFE4AE3B99AC856C4F8A2D4AD2B4F8E514F7D202BA44
```

不一致就**不要运行**。

---

## 两个选择怎么选

| 你的情况 | 建议 |
|---|---|
| 已经有代理，能访问 clashplus.io | **方式一**，从官网下最新版 |
| 还没有代理，需要先有客户端才能出去 | **方式二**，装完连上之后再从官网更新 |
| 在意版权合规 | **方式一** |
| 需要精确的版本保证 | **方式一**（官网有更新日志） |

---

## 装完之后

Clash 客户端只负责「连出去」。连上之后如果想：

- 让系统时区跟上代理出口所在地
- 让浏览器语言跟上出口国家
- 防 WebRTC 泄漏真实 IP
- 检查 DNS 有没有泄露

用本项目的 **ClashSwitch.exe**：

```powershell
# 以管理员身份运行
.\ClashSwitch.exe

# 或者只做检查
.\ClashSwitch.exe --selftest
```

---

## 免责声明

本目录的安装包**按原样提供**，不做任何担保。

- 本项目不修改、不破解、不重新打包这些软件
- 本项目不提供任何代理服务或订阅
- 使用这些软件产生的任何后果由使用者自行承担
- 如果版权方要求移除，会立即删除

如果你需要这些软件的技术支持，请联系 [clashplus.io](https://clashplus.io) 官方渠道。
