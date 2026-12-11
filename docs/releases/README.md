# 发版说明存档

每个版本一份 Markdown，**和 GitHub Release 上的正文是同一份内容**。

## 为什么放在这里

这些文字以前是写到 `%TEMP%\rn495.md` 再用 `gh release create --notes-file` 的，
发完就留在临时目录里没人管 —— 一次会话留了 42 个文件。

而且**本地一份存档都没有**：想查「v4.7.0 到底改了什么」只能上 GitHub 网页翻。

现在改成写进项目：

- 版本控制里能 diff、能搜
- `gh release create --notes-file docs/releases/vX.Y.Z.md` 直接用
- 不再产生临时文件

## 发版流程

```powershell
# 1. 先写 release notes（就是这份文件）
#    文件名必须是 docs/releases/<tag>.md，tag 和版本号一致

# 2. 跑回归
powershell -NoProfile -ExecutionPolicy Bypass -File tools\regress.ps1

# 3. 提交（notes 跟着代码一起进版本控制）
git add -A
git commit -m "..."

# 4. 建 tag + Release
powershell -NoProfile -ExecutionPolicy Bypass -File tools\release.ps1 v4.9.6
```

`tools\release.ps1` 会：
- 检查 `docs/releases/<tag>.md` 存在（缺了就报错，不让你发没说明的版本）
- 打 zip、建 tag、`gh release create --notes-file`
- **自动清理** `%TEMP%` 下的临时文件

## 索引

| 版本 | 内容 |
|---|---|
| [v4.9.5](v4.9.5.md) | 环境快照 + 设置文件版本迁移 |
| [v4.9.4](v4.9.4.md) | 所有 CLI 结果文件默认脱敏 |
| [v4.9.3](v4.9.3.md) | 修「点完功能卡好久」（重活挪出 UI 线程） |
| [v4.9.2](v4.9.2.md) | 修提权重启后两个进程都没了 |
| [v4.9.1](v4.9.1.md) | 修浏览器语言改不回来 |
| [v4.9.0](v4.9.0.md) | 节点体检同 /24 代理传染判定 |
| [v4.8.0](v4.8.0.md) | 状态面板心跳刷新 + 默认不重启 Clash |
| [v4.7.0](v4.7.0.md) | 窗口拖拽缩放（圆角区域不跟随尺寸） |
| [v4.6.1](v4.6.1.md) | 提权重启加固 + Console 异常崩溃 |
| [v4.6.0](v4.6.0.md) | 节点体检：拿配置文件凭据逐条实测 |

更早的版本（v4.5.x 及以前）在重建仓库时没有保留，见
[lessons.md 第九章](../lessons.md)。
