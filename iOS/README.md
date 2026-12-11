# Quota Rings · iPhone 主屏幕小组件

从 App Store 安装 Scriptable，由它运行四环脚本。这个方式不需要 Xcode、开发者会员或定期重签。[下载 Scriptable](https://apps.apple.com/cn/app/scriptable/id1405459188) · [Scriptable 小组件指南](https://scriptable.app/docs/first-widget/)

## 从 Mac 同步四环

1. 在 Mac 和 iPhone 使用同一 Apple 账户并打开 iCloud 云盘。在 iPhone 打开 Scriptable，允许使用 iCloud。如果还没有 Scriptable 文件夹，先新建并保存一个临时脚本，等待 Mac 的 iCloud 云盘出现该文件夹。
2. 在 Mac 上运行 Quota Rings 1.3 或更高版本，等到圆环有读数。完整解压 `QuotaRings-iOS.zip`，双击 **Sync-iPhone.command**，输入 **1** 并回车。首次打开时如需确认来源，可查看 [Apple 说明](https://support.apple.com/zh-cn/102445)。
3. 等待手机的 Scriptable 列表出现 **QuotaRings**，运行它并选「刷新并预览」。在 iPhone 主屏幕长按空白处，添加 **中号 Scriptable** 小组件，再长按它选择「编辑小组件」，把脚本设为 **QuotaRings**。
4. 如需停用，在 Mac 再次打开 **Sync-iPhone.command**，输入 **2**。iCloud 中会保留脚本和最后一份快照，可自行从 Scriptable 文件夹移除 `QuotaRings.js` 和 `QuotaRings.json`。

## 只在手机上查询网关

可以单独使用第四环。将解压后的 **QuotaRings.js** 保存至 iCloud 云盘的 Scriptable 文件夹，或将其内容粘贴到 Scriptable 中名为 **QuotaRings** 的新脚本，然后按上面的第 3 步添加组件。

在 Scriptable 内运行脚本，点「设置第四环直查」，输入 HTTPS 网关地址和密钥。脚本会用 Bearer 认证读取该地址的 `/api/stats`，遇到重定向会停止。只支持提供 `current_user.daily_limit` 与 `today_used_tokens` 或 `current_user.daily_credit_limit` 与 `today_credit` 的接口。有两种限额时，圆环显示剩余比例较低的一种。

通过测试后，地址和密钥由 Scriptable 钥匙串保存。请只运行可信脚本。要移除凭据，在 Scriptable 内运行 **QuotaRings**，选择「取消直查，恢复 Mac 第四环」。

## 数据和时间

- Mac 端由当前用户的 LaunchAgent `local.quota-rings.iphone` 在登录期间每 5 分钟读取本地数据库。它按保存的圆环位置和周期生成一份快照，最近模型引起的临时换位仅在桌面生效。Mac 休眠或桌面应用退出时，前三环可能停留在旧读数，启用直查的第四环可独立刷新。
- 用户选择开启后，工具将脚本和快照写入个人 iCloud 云盘。快照仅包含图标类型、剩余比例或余额及币种、读数时间、可用的重置时间。网关地址、密钥、聊天、调用明细和趋势历史均留在原设备。手机在本地缓存上次快照。
- 组件每次请求最早 15 分钟后刷新，实际调度由 iOS 决定。超过 20 分钟或网关失联时，旧读数会变暗，已过重置时间的读数显示「待更新」。需要马上看最新可用值时，在 Scriptable 中选择「刷新并预览」。[Apple 刷新机制](https://developer.apple.com/documentation/widgetkit/keeping-a-widget-up-to-date/)
- 重新执行选项 **1** 可更新随包脚本。遇到同名手改文件，请先在 Scriptable 中将它改名。可在终端执行 `zsh Sync-iPhone.command --preview`，仅查看本次导出的 JSON。

[返回 Quota Rings](https://github.com/Brandon030722/QuotaRings) · [OpenAI 标志来源](https://openai.com/brand/)
