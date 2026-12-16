# 把 Quota Rings 放到 iPhone 主屏幕 · 1.6.12

**推荐使用扫码同步**。你需要一台运行 Quota Rings 的电脑（Mac 版 1.5 起，Windows 版 1.6.10 起）和一部装有 Scriptable 的 iPhone。两台设备可以使用不同的 Apple 账户，手机离开家后也能通过蜂窝网络查看四环。使用 App Store 版 Scriptable 即可，免去 Xcode、开发者会员和定期重签。

[Mac 一键安装](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-macOS.zip) · [Windows 一键安装](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Windows.exe) · [下载 Scriptable](https://apps.apple.com/cn/app/scriptable/id1405459188) · [直接下载 QuotaRingsGo.js](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRingsGo.js)

<img src="images/widget-preview.png" alt="中号手机小组件的四环模拟预览" width="350">

上图由手机脚本、演示读数和深色磨砂背景模拟生成。中号布局参考 350 × 164 点的系统电池组件。正常显示时只保留四个环和读数。要看更新时间，在 Scriptable 里运行脚本。离线、等待连接或读数过期时，主屏幕会显示提示。

**已经配对的用户**可以查看脚本第三行的版本号。更新到 1.6.12 时，用本包里的 `QuotaRingsGo.js` 覆盖手机 Scriptable 文件夹中的同名脚本，打开脚本点「刷新并预览」。无需重新扫码或移除现有小组件。不要点「断开并清除手机读数」。文件夹同步和直接查询网关的用户请更新 `QuotaRings.js`。

## 第一步　在电脑上打开引导

**Windows**　运行安装包，等四环出现读数。右键四环或托盘图标，选 **连接手机同步… → iPhone**。如果已配对，入口显示「手机同步 · 已连接…」。

**Mac**　解压 Mac 安装包，双击 **Install Quota Rings.app**。等桌面至少有一个圆环显示读数。首次启动时会出现下面的窗口。已经关闭过窗口的用户，右键桌面四环或点击菜单栏圆环，再选 **「连接手机… → iPhone」**。Mac 1.5.x 中此菜单叫「连接 iPhone…」。

![Mac 版的可选 iPhone 引导窗口](images/mac-setup.png)

只需要桌面版时，点红色关闭键、按 Esc 或点「暂时跳过」。下次启动会记住这个选择。之前已通过独立版 Quota Rings Go 配对的用户可直接打开该菜单管理连接。

## 第二步　把脚本放到手机

1. 在 iPhone 安装 Scriptable，打开一次，允许使用 iCloud 云盘。
2. 在 Windows 引导中点 **显示脚本下载码**，用手机相机扫码下载。使用 Mac 时，可在引导中点 **隔空投送**，选择自己的 iPhone。将手机收到的 **QuotaRingsGo.js** 保存到「文件 → 浏览 → iCloud 云盘 → Scriptable」。
3. 打开手机的 Scriptable，在列表里确认脚本名是 **QuotaRingsGo**。此处使用手机自己的文件夹，两个账户之间无需共享文件夹。

如果隔空投送不方便，用手机 Safari 打开本页顶部的脚本下载链接，再把下载的文件移入 Scriptable 文件夹。也可点 Mac 引导里的「显示脚本」，复制整个文件的内容，在手机 Scriptable 新建同名脚本并粘贴。若出现 `QuotaRingsGo 2`，请先处理重名，再将要使用的脚本命名为 `QuotaRingsGo`。

## 第三步　扫码连接

1. 若显示了脚本下载码，先收起下载码。在电脑上点 **生成配对码**，用 iPhone 自带的相机在 5 分钟内扫码。
2. 轻点相机识别出的 Scriptable 链接，在手机上点 **「连接」**。保持两边的窗口打开，等待手机出现四环预览。
3. 电脑显示已连接后可关闭引导窗口。配对码和配对链接包含解密凭据，只在自己的设备上使用，避免将它们放进截图或公开反馈。

如果相机无法打开脚本，在电脑上点「复制配对链接」，通过自己的设备安全传递链接。在 iPhone 里运行 **QuotaRingsGo**，点「粘贴配对链接」，输入链接并确认。推荐直接扫码，尤其是两个 Apple 账户不同的情况。

<a id="widget-settings"></a>

## 第四步　添加到主屏幕

长按 iPhone 主屏幕的空白位置，选择「编辑 → 添加小组件」或点左上角的「＋」。搜索 **Scriptable**，选中号横向组件并添加。已有组件可以直接长按，选择「编辑小组件」。[Scriptable 官方指南](https://scriptable.app/docs/first-widget/)

| 设置项 | 怎么选 |
| --- | --- |
| **Script** | 选已配对的新版 `QuotaRingsGo`。如果有多份，在 Scriptable 中运行准备选的那份，确认菜单顶部有「组件运行」和「Mac 发送」。已配对的 `QuotaRingsGo 4` 等带编号副本也可以使用，编号不代表版本。 |
| **When Interacting** | 点 **Open App**，选 **Run Script**。这样点空白处也能进入脚本。支持交互的版本可以直接点圆环刷新。 |
| **Parameter** | 留空。这里不需要填时间、密钥或配对链接。 |

点面板外的空白处退出编辑，回到主屏幕轻点圆环。可以在脚本菜单里查看「手动刷新」时间。点按设置只影响交互，后台刷新由 iOS 安排。[Scriptable 点按选项](https://apps.apple.com/cn/app/scriptable/id1405459188)

## 背景与磨砂

在 Scriptable 里运行脚本，点 **「背景与磨砂」**。改背景不影响配对和刷新设置。

- **自动背景**在 iOS 27.2 及以上、且 Scriptable 支持时使用系统透明背景。壁纸、玻璃和边缘高光由主屏幕外观决定。其他环境使用深色磨砂。[Scriptable 背景说明](https://scriptable.app/docs/reference/listwidget/#backgroundstyle)
- **使用深色磨砂**可以直接获得上图的深色效果，无需读取照片。
- **从相册选择壁纸**可以让背景匹配自己的壁纸。先在没有图标和组件的主屏幕空白页截图，选中这张图，再按组件位置选择「顶部」「中间」或「底部」。从「标准磨砂」开始，想透出更多壁纸就选「轻磨砂」，想让数字更醒目就选「浓磨砂」。需要换挡时重新选图即可。

竖屏定位按 402 × 874 点主屏幕的比例估算。若位置不准或使用了放大显示，先把对应的壁纸区域裁成约 350∶164 的横图再选。脚本只在手机本地保存模糊后的小色块，不上传照片。截图背景是静态的，换壁纸或移动组件后请重新选图。「恢复自动背景」会移除已保存的背景。组件下方的 Scriptable 名称和系统圆角由 iOS 管理。

## 更新、停用与隐私

- **更新脚本**。在手机上用新版脚本覆盖同名的 QuotaRingsGo.js。已有的钥匙串配对和桌面组件可以继续使用。使用文件夹同步时，替换的是 QuotaRings.js。
- **自动刷新**。桌面应用每 5 分钟检查一次，读数变化时加密发送，相同读数通常每 10 分钟补发，中转余量不足时降频。手机提交的 5 分钟是最早可刷新的时间。Apple 对常用组件给出的典型范围约为每 15–60 分钟刷新一次，间隔会随使用情况变化。[Apple 小组件刷新机制](https://developer.apple.com/documentation/widgetkit/keeping-a-widget-up-to-date/) · [Scriptable 刷新时间](https://scriptable.app/docs/reference/listwidget/#refreshafterdate)
- **直接刷新**。扫码版在 iOS 17 及以上、支持交互的 Scriptable 中可轻点四环，在主屏幕重新获取电脑已发送的读数。旧版会尝试打开脚本直接预览。点按不会强制唤醒电脑。需要时先在电脑的手机同步窗口里点「立即同步」。[Scriptable 小组件交互](https://scriptable.app/docs/reference/widgetstack/#setactiontitle-options)
- **离线和休眠**。手机保留最近一次验证通过的四个读数。电脑休眠、Windows 桌面程序退出或网络故障时，旧读数会变暗或标为缓存。桌面临时调整的最近模型顺序仅在电脑上生效，手机按保存的位置显示。
- **停止同步**。在电脑的手机同步窗口点「停止同步」，再在手机运行脚本并选「断开并清除手机读数」。重新配对会生成新密钥。关闭窗口只会退出引导。曾用过 iCloud 文件夹同步的用户可运行原来的 `Sync-iPhone.command`，输入 **2** 单独停止旧任务。
- **传输的内容**。手机确认后，Windows 由桌面进程发送，收进托盘后仍会同步。Mac 的当前用户后台任务 `local.quota-rings.phone-relay` 发送用 ChaCha20-Poly1305 加密的四环快照。内容限于图标类型、剩余比例或余额及币种、读数时间、重置时间和发送时间。API 密钥、聊天、模型明细、每日 AI 账单与历史数据库留在电脑。配对密钥保存在电脑本机与手机的 Scriptable 钥匙串。
- **中转服务**。ntfy.sh 接收一次性配对确认和加密快照，可见网络地址、时间、消息大小和随机频道名。服务的可用性和限额会影响更新。[服务限额](https://docs.ntfy.sh/publish/) · [缓存读取](https://docs.ntfy.sh/subscribe/api/)

## 只有手动刷新时才看到更新

请先更新 [Scriptable](https://apps.apple.com/cn/app/scriptable/id1405459188) 和扫码版脚本。在主屏幕长按组件，确认选中的是刚更新的那份脚本。下次出现延迟时，在 Scriptable 中运行同一份脚本，先看菜单顶部的时间，再决定是否手动刷新。

| 菜单记录 | 如何判断 |
| --- | --- |
| 组件运行 | 小组件最近一次自行请求数据的时间和结果。刚升级时没有旧记录。长时间没有变化，检查组件选中的脚本和低电量模式。 |
| Mac 发送 | 手机已验证并保存的最近一份快照的发送时间，连接 Windows 时沿用同一字段名。若组件反复运行成功，这个时间却很旧，检查电脑是否联网、休眠或暂停了同步。 |
| 手动刷新 | 轻点四环或使用「刷新并预览」发起的最近一次请求。和组件运行记录分开保存。 |

遇到短暂网络错误，后台会尝试重试一次。中转限流时保留缓存，等下一次调度。显示「未完成」表示上次运行没有留下完成记录。刷新记录只在手机本地保留最近的时间和状态，断开配对时清除。

## 常见问题

| 遇到的情况 | 处理方法 |
| --- | --- |
| 手机提示找不到脚本 | 确认列表里是 `QuotaRingsGo`，检查有无重复扩展名或数字后缀。 |
| 扫码后未连接 | 确认电脑已显示额度，两端都能访问 ntfy.sh。若配对码已过期，重新生成后再扫。 |
| 组件只显示一个网关或提示共享未连接 | 在主屏幕「编辑小组件」里，把文件夹版 `QuotaRings` 改成扫码版 `QuotaRingsGo`。 |
| 电脑有读数，手机一直显示旧数据 | 在电脑的手机同步窗口中检查上次同步时间，点「立即同步」，再在手机预览。检查系统是否允许后台项目运行。 |
| 从独立版升级 | 继续用原来的手机脚本和配对。在主程序里管理连接即可，旧的独立窗口可以关闭。 |

## 其他连接方式

下面的文件夹模式和手机直查使用 **QuotaRings.js**，与上面的扫码模式各自独立。已经扫码成功的用户可以到此结束。[下载完整手机包](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-iOS.zip)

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

## 文件夹模式的数据和时间

- Mac 端由当前用户的 LaunchAgent `local.quota-rings.iphone` 在登录期间每 5 分钟读取本地数据库。它按保存的圆环位置和周期生成一份快照，最近模型引起的临时换位仅在桌面生效。Mac 休眠或桌面应用退出时，前三环可能停留在旧读数，启用直查的第四环可独立刷新。
- 同账号模式把脚本和快照写入个人 iCloud 云盘。跨账号模式下，Mac 只向选定的共享文件夹写入快照。快照仅包含图标类型、剩余比例或余额及币种、读数时间、可用的重置时间。网关地址、密钥、聊天、调用明细和趋势历史均留在原设备。手机在本地缓存上次快照。
- 组件每次请求最早 5 分钟后刷新，实际调度由 iOS 决定。超过 20 分钟或网关失联时，旧读数会变暗，已过重置时间的读数显示「待更新」。需要马上看最新可用值时，在 Scriptable 中选择「刷新并预览」。[Apple 刷新机制](https://developer.apple.com/documentation/widgetkit/keeping-a-widget-up-to-date/)
- 重新执行选项 **1** 可更新随包脚本。遇到同名手改文件，请先在 Scriptable 中将它改名。可在终端执行 `zsh Sync-iPhone.command --preview`，仅查看本次导出的 JSON。

[返回 Quota Rings](https://github.com/Brandon030722/QuotaRings) · [OpenAI 标志来源](https://openai.com/brand/)
