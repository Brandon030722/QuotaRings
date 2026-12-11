# Quota Rings · iPhone 主屏幕小组件

从 App Store 安装 Scriptable，由它运行四环脚本。这个方式不需要 Xcode、开发者会员或定期重签。[下载 Scriptable](https://apps.apple.com/cn/app/scriptable/id1405459188) · [Scriptable 小组件指南](https://scriptable.app/docs/first-widget/)

## 跨网络扫码同步

使用独立的 **Quota Rings Go** 配对工具。两个设备可以登录不同的 Apple 账户，手机在蜂窝网络下也能更新。Mac 需要连接网络并运行 Quota Rings。

1. 打开 Mac 的 **Quota Rings Go.app**，点「隔空投送」。在 iPhone 接收 `QuotaRingsGo.js` 并存入「文件 → iCloud 云盘 → Scriptable」。确认 Scriptable 中的名称为 **QuotaRingsGo**。也可点「显示脚本」，将文件内容复制到手机同名脚本。
2. Mac 点「生成配对码」。五分钟内用手机相机扫码，打开 Scriptable，点「连接」。保持两个窗口开启，等待预览。相机无法打开时，Mac 可点「复制配对链接」，在手机运行脚本，选择「粘贴配对链接」。链接包含私密配对材料，请只传给自己的设备。
3. 在手机主屏幕添加中号 Scriptable 小组件，长按编辑并选择 **QuotaRingsGo**。已经有中号组件时直接换脚本即可。

Mac 收到手机确认后才启动加密同步。登录期间每 10 分钟向 ntfy.sh 发送一份用 ChaCha20-Poly1305 加密的四环快照。中转服务可见网络地址、时间、消息大小和随机频道名。配对密钥由 Mac 在用户专用目录中保存，iPhone 使用 Scriptable 钥匙串。密钥通过配对码交给手机，中转只收到一次性确认和密文。手机缓存最近一次验证通过的四个读数，更新频率由 iOS 调度。Mac 休眠、离线或桌面版停止采集时，手机可能显示旧数据。[中转限额](https://docs.ntfy.sh/publish/) · [iOS 刷新机制](https://developer.apple.com/documentation/widgetkit/keeping-a-widget-up-to-date/)

关闭配对窗口后会继续同步。要停用，在 Mac 的 **Quota Rings Go** 点「停止同步」，在手机脚本中选「断开并清除手机读数」。再次配对会生成新的密钥。之前启用过下方的 iCloud 文件夹同步时，可单独运行原来的 **Sync-iPhone.command**，输入 **2** 停止旧任务。

## 两个 iCloud 账户通过共享文件夹同步四环

两台设备都要打开 iCloud 云盘，且能接受彼此的 iCloud 协作邀请。Mac 先运行 Quota Rings 1.3 或更高版本，等圆环有读数。

1. **导入手机脚本**。在 iPhone 打开 Scriptable 并允许使用 iCloud。把解压后的 `QuotaRings.js` 通过「隔空投送」传到 iPhone，存入「文件 → iCloud 云盘 → Scriptable」。也可以在 Scriptable 新建脚本，粘贴文件内容，命名为 `QuotaRings`。
2. **生成配对码**。在 Scriptable 里运行 **QuotaRings**，选择「跨账号同步四环」。记下六位码。之后可再次运行查看。
3. **只共享专用文件夹**。在手机「文件 → iCloud 云盘 → Scriptable」中长按 **QuotaRingsSync**，点「共享」，在标题下方的菜单选「共享链接」或「协作」，允许所选用户编辑。只邀请 Mac 正在使用的 Apple 账户。共享文件夹里只应有配对标识和四环快照。请将脚本留在上一级 Scriptable 目录。[Apple 文件夹协作说明](https://support.apple.com/zh-cn/guide/iphone/iph17f9f92a6/ios)
4. **连接 Mac**。在 Mac 接受邀请，等访达中能看到并下载 `QuotaRingsSync/Pairing.txt`。完整解压安装包后，双击 **Sync-iPhone.command**，输入 **3**，回车，再输入配对码并选择收到的 **QuotaRingsSync** 文件夹。首次连接立即写入，之后每 5 分钟更新。
5. **添加到主屏幕**。手机等共享文件夹里出现 `QuotaRings.json` 后，在 Scriptable 内运行「刷新并预览」。长按主屏幕空白处，添加中号 Scriptable 小组件，长按「编辑小组件」并选择 **QuotaRings**。曾设置过手机直查时，可在脚本菜单选择「取消直查，恢复 Mac 第四环」。

六位码用来核对文件夹，访问权限由 iCloud 协作控制。若显示「共享未连接」，请核对文件夹、下载状态和编辑权限，再执行第 4 步。要停止同步，在 Mac 运行同步工具选 **2**，在 iPhone 的「文件」中停止共享。已有快照会保留。手机切回同账号模式后，Mac 需重新运行工具选 **1** 才会改用同账号路径。

## 同一 iCloud 账户同步四环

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
- 同账号模式把脚本和快照写入个人 iCloud 云盘。跨账号模式下，Mac 只向选定的共享文件夹写入快照。快照仅包含图标类型、剩余比例或余额及币种、读数时间、可用的重置时间。网关地址、密钥、聊天、调用明细和趋势历史均留在原设备。手机在本地缓存上次快照。
- 组件每次请求最早 15 分钟后刷新，实际调度由 iOS 决定。超过 20 分钟或网关失联时，旧读数会变暗，已过重置时间的读数显示「待更新」。需要马上看最新可用值时，在 Scriptable 中选择「刷新并预览」。[Apple 刷新机制](https://developer.apple.com/documentation/widgetkit/keeping-a-widget-up-to-date/)
- 重新执行选项 **1** 可更新随包脚本。遇到同名手改文件，请先在 Scriptable 中将它改名。可在终端执行 `zsh Sync-iPhone.command --preview`，仅查看本次导出的 JSON。

[返回 Quota Rings](https://github.com/Brandon030722/QuotaRings) · [OpenAI 标志来源](https://openai.com/brand/)
