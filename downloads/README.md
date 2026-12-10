# 客户端下载

> [!IMPORTANT]
> **本仓库不存放、不再分发任何第三方代理客户端安装包。**
>
> 之前这里放过一个 ClashPlus 1.2.6 的离线备份。那是第三方**闭源商业软件**
> （版权方 clashplus.io，`All rights reserved`），再分发不构成任何授权，
> 而且它是 **34 MB 的未签名二进制** —— 既拖慢克隆，又让人没法验证真伪。
> 已经移除了。

---

## 请从官网下载

**<https://clashplus.io>**

| 平台 | 说明 |
|---|---|
| Windows x64 | 官网首页下载 |
| macOS Intel / Apple Silicon | 官网首页下载 |
| Android / 鸿蒙 | 见官网 Android 页 |
| iOS | App Store 搜索 `Clash Plus` |
| Linux | 见官网 Linux 页 |

**为什么建议官网**

- 总是最新版
- 来源可验证（HTTPS + 官方域名）
- 合规：官方渠道分发，不涉及第三方再分发

**唯一的不方便**：访问 clashplus.io 本身可能需要先有代理。
如果你正卡在这个先有鸡还是先有蛋的环节，可以先用手机热点 / 朋友分享的节点过渡，
或者改用其它你能拿到的客户端（本项目支持多种，见主 README 的「支持的客户端」）。

---

## 装完之后

Clash 客户端只负责「连出去」。连上之后如果想：

- 让系统时区跟上代理出口所在地
- 让浏览器语言跟上出口国家
- 防 WebRTC 泄漏真实 IP
- 检查 DNS 有没有泄露
- 逐条实测哪个节点最值得用

用本项目的 **ClashSwitch.exe**：

```powershell
# 图形界面（建议以管理员身份运行）
.\ClashSwitch.exe

# 只做检查
.\ClashSwitch.exe --selftest

# 逐条实测所有节点
.\ClashSwitch.exe --node-test
```

---

## 免责声明

本项目（Clash-Switch，MIT）不对任何第三方客户端做担保、修改、破解或重新打包。

- 本项目不提供任何代理服务或订阅
- 使用第三方软件产生的任何后果由使用者自行承担
