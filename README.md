<p align="center">
  <img src="docs/app-icon.png" width="92" alt="Quota Rings">
</p>

<h1 align="center">Quota Rings</h1>

<p align="center">把 Codex、Antigravity、Claude Code 和 API 网关的额度，放进桌面的四个圆环。</p>

<p align="center">
  <a href="https://github.com/Brandon030722/QuotaRings/releases/latest"><img alt="GitHub Release" src="https://img.shields.io/github/v/release/Brandon030722/QuotaRings?label=Release&color=36ad69&style=flat-square"></a>
  <a href="LICENSE"><img alt="MIT License" src="https://img.shields.io/github/license/Brandon030722/QuotaRings?label=License&color=228767&style=flat-square"></a>
  <a href="https://github.com/Brandon030722/QuotaRings/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/Brandon030722/QuotaRings/total?color=397cc7&label=Downloads&style=flat-square"></a>
  <a href="https://github.com/Brandon030722/QuotaRings/commits/main"><img alt="Last commit" src="https://img.shields.io/github/last-commit/Brandon030722/QuotaRings?label=Activity&color=516578&style=flat-square"></a>
</p>

<p align="center">
  <a href="https://github.com/Brandon030722/QuotaRings/actions/workflows/macos.yml"><img alt="macOS 和 iPhone 测试" src="https://github.com/Brandon030722/QuotaRings/actions/workflows/macos.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/Brandon030722/QuotaRings/actions/workflows/windows.yml"><img alt="Windows 测试" src="https://github.com/Brandon030722/QuotaRings/actions/workflows/windows.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/Brandon030722/QuotaRings/actions/workflows/android.yml"><img alt="Android 模拟器测试" src="https://github.com/Brandon030722/QuotaRings/actions/workflows/android.yml/badge.svg?branch=main"></a>
</p>

<p align="center">
  <a href="https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-macOS.zip"><strong>下载 macOS 版</strong></a>　·　
  <a href="https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Windows.exe"><strong>下载 Windows 版</strong></a>　·　
  <a href="https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Android.apk"><strong>下载 Android APK</strong></a>　·　
  <a href="https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-iOS.zip"><strong>下载 iPhone 脚本包</strong></a>
</p>

<p align="center">
  <a href="https://quota.youshu-archive.com/">官方网站与直接下载</a>　·　
  <a href="https://github.com/Brandon030722/QuotaRings/releases/tag/v1.6.13">1.6.13 更新说明</a>　·
  <a href="Android/README.md">Android 图文教程</a>　·　
  <a href="iOS/README.md">iPhone 图文教程</a>　·　
  <a href="https://github.com/Brandon030722/QuotaRings/releases/latest/download/SHA256SUMS.txt">下载校验清单</a>
</p>

> [!IMPORTANT]
> **Mac 首次安装**时可能看到 **“Install Quota Rings” Not Opened**。当前安装器未经 Apple 公证。请先点「完成」（Done），再按[校验与打开步骤](#mac-首次安装提示)确认安装包来源。

| macOS | Windows |
| :---: | :---: |
| ![Mac 四环](docs/demo-rings.png) | ![Windows 四环](docs/windows-rings.png) |
| **Android** | **iPhone** |
| <img src="Android/images/widget.png" alt="Android 原生小组件" width="428"> | <img src="iOS/images/widget-preview.png" alt="iPhone Scriptable 小组件" width="428"> |

四端预览使用相同的演示读数。Mac 和 Windows 展示桌面实际渲染，Android 由模拟器绘制原生小组件，iPhone 使用 Scriptable 绘制代码模拟。背景模糊和透明效果取决于系统与桌面设置。

在电脑上点开网关的某一天，查看每个模型消耗的 Token 和调用次数。历史记录保存在本机。手机小组件可以从 Mac 或 Windows 接收加密的四环读数，支持不同账号和跨网络查看。

## 1.6.13 更新

- **本机 API 花费优先** · 小票中央放大显示本机费用，网关金额在下方另列一行。两边可能记录同一次请求，金额不相加。只看网关或本机暂无可计价记录时，网关金额会放大显示。
- **今日 AI 账单** · 在 Mac 或 Windows 上右键四环，选择「今日 AI 账单…」。正面按来源和模型列出费用，双击翻面查看请求和 Token。支持中文、英文和双语，可以拖动纸张、保存 PNG 或打印。
- **菜单更短** · 将各平台的读数和详情收进「来源与额度」，桌面显示和启动选项分组排列。
- **提醒跟随可见位置** · 圆环被遮挡时，完成气泡从鼠标所在屏幕的左侧滑出。全屏、隐藏或收进托盘时保持安静。
- **四端安装文件** · Mac 更新至 1.6.13，Windows 更新至 1.6.13.0。Android 和 iPhone 沿用 1.6.12，无需重装或重新配对。[HarmonyOS NEXT](HarmonyOS/README.md) 继续提供源码。

<p align="center">
  <a href="https://quota.youshu-archive.com/receipt.html"><img src="docs/daily-receipt.png" width="350" alt="今日 AI 账单模拟样张，本机 API 估算 227.92 美元，网关实际扣费 18.70 美元，分别显示"></a>
</p>

[试用互动样张（模拟数据）](https://quota.youshu-archive.com/receipt.html) · [计费口径](docs/desktop-usage.md#今日-ai-账单) · [四端下载](https://github.com/Brandon030722/QuotaRings/releases/tag/v1.6.13)

### 桌面版更新提醒

**Mac 和 Windows 在有新版本时才提醒你。** 每次启动和运行期间每 6 小时，四环会在后台检查 GitHub 正式版。看到版本号和更新说明后，可以立即更新、稍后提醒，或只跳过这个版本。

- **Mac 旧版** · 1.5.1 至 1.6.7 用户右键四环 →「检查更新…」即可升级。更早版本请下载一次新版安装包。
- **Windows 1.6.8 之前的版本** · 先右键四环退出，再下载运行一次 [1.6.13 安装包](https://github.com/Brandon030722/QuotaRings/releases/download/v1.6.13/QuotaRings-Windows.exe)。之后可直接在应用内升级。
- Android 可直接覆盖安装，iPhone 可替换同名脚本。两端都无需重新配对。

### Mac 自动避让

**拖动时，四环可以经过其他桌面小组件。** 遇到不能停放的位置，白色圆角框标出最近的可用位置。松手后弹到框里。靠近直边仍有玻璃拉伸效果。[试试交互演示](https://quota.youshu-archive.com/#features)

- 可选的图标让位需要允许控制访达。请将桌面按手动方式排列，四环移开、隐藏或正常退出时，未被手动挪走的图标会尝试回到原位。图标坐标只在内存中使用，不移动文件本身。[适用条件](docs/desktop-usage.md#mac-自动避让)

- 小组件避让默认开启。右键四环 →「桌面显示」→「自动避让桌面小组件」可以单独关闭。按住 Option 拖动可暂时跳过吸附，仍会避让。开启「减弱动态效果」后不会拉伸或回弹。
- 只在本机判断可识别的桌面窗口边界，无需录屏。系统未提供独立边界或桌面空间不足时，仍可能重叠。
- Windows 保持原有桌面层级。

### Mac 和 Windows 贴边操作

**把四环拖到桌面边缘。** 玻璃会向边缘拉伸，松手后轻轻回弹。贴在左右时四环收成一列，顶部、底部保持横排，往屏幕中央拉开就能恢复。竖排时详情和完成提醒会向屏幕内侧展开。

- 右键 →「桌面显示」→「贴边位置」可手动指定位置。关闭「保持置顶」，普通窗口就能盖住四环。
- 按住 Mac 的 Option 或 Windows 的 Alt 拖动可跳过这一次吸附，也可在菜单中关闭自动吸附。
- [在官网拖动四环试试看](https://quota.youshu-archive.com/#features) · [桌面操作说明](docs/desktop-usage.md)

### 花费与任务提醒

**今日 AI 账单**　右键四环 →「今日 AI 账单…」。小票正面按模型列费用，背面列请求和 Token。可抓住纸张晃动、双击翻面，切换中英文或双语，保存 PNG 或打印。[账单口径与操作](docs/desktop-usage.md#今日-ai-账单)

**看清每个模型的花费。** 左键点圆环 →「今日花费」，按今天、近 7 天或近 30 天查看金额和调用次数。点模型名可展开输入、输出和缓存 Token，点「设单价」可自填人民币或美元费率。实扣、网关折算和估算分别列出。仅有余额或订阅额度百分比时，无法推算单个模型的花费。

**任务完成后，提醒跟着圆环走。** 对应环可见时，气泡指向它。环被挡住或没排进四环时，气泡从鼠标所在屏幕左侧居中滑出，约 3 秒后收回。全屏或手动收起四环期间保持静默，恢复后不补弹。长标题自动缩短。右键 →「任务完成气泡」，可预览、仅显示模型或关闭提醒。支持 Codex、Claude Code、Antigravity 和明确提供对话结束信息的网关。普通 API 请求成功不会单独触发。

| Mac 任务完成提醒 | Windows 任务完成提醒 |
| --- | --- |
| ![Mac 模拟长标题](docs/demo-task.png) | ![Windows 模拟长标题](docs/windows-task.png) |

[模型花费、价格来源与提醒设置](docs/desktop-usage.md)　·　[网页版演示](https://quota.youshu-archive.com/#features)

## iPhone 小组件

- **iPhone 四环**参考系统中号电池组件重新排版。日常只显示图标和读数，运行脚本可选三档壁纸磨砂和透光程度。
- **点一下圆环刷新**。新版扫码脚本在支持交互的 Scriptable 中可直接获取 Mac 最近发送的读数。菜单分别显示组件运行、Mac 发送和手动刷新时间，方便[排查刷新延迟](iOS/README.md#只有手动刷新时才看到更新)。后台最早 5 分钟后刷新，实际时间由 iOS 决定。
- **升级手机脚本**。用 [QuotaRingsGo.js](https://github.com/Brandon030722/QuotaRings/releases/download/v1.6.13/QuotaRingsGo.js) 覆盖手机上的同名文件即可保留配对。也可以先在 Mac 右键「检查更新…」，再用「连接手机… → iPhone → 隔空投送」发送新版。Mac 升级后仍需在 iPhone 保存脚本。

## 桌面外观与同步

- **Mac 外观**随桌面焦点切换。标准布局为 344 × 164 点，环内图标缩小 5%。右键「桌面显示」还能切到加宽或紧凑布局。
- **Mac 和 Windows 开机自启动**默认关闭。需要时右键四环，在「偏好设置」中勾选「开机自启动」，下次登录后就会自动打开。
- **手机同步**支持 Mac 和 Windows，读数变化时以约 5 分钟为目标间隔，读数未变时减少发送。iPhone 和 Android 请求 5 分钟的刷新间隔，手机系统和中转服务可能延后实际刷新。

<details>
<summary>对比 Mac 桌面聚焦和失焦时的外观</summary>

| 显示桌面 | 在其他窗口工作 |
| :---: | :---: |
| ![桌面聚焦时的彩色四环](docs/demo-rings.png) | ![桌面失焦时的柔白四环](docs/demo-dimmed.png) |

</details>

## 安装和首次启动

| 平台 | 如何安装 | 安装位置 |
| --- | --- | --- |
| macOS 14+ · Apple 芯片和 Intel | 解压 [Mac 安装包](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-macOS.zip)，双击 **Install Quota Rings.app**。安装器替换旧版后自动打开。已有 1.5.1 及以上版本可直接右键「检查更新…」 | `~/Applications/QuotaRings.app` |
| Windows 10/11 · .NET Framework 4.8 | 右键退出正在运行的旧版，再双击 [QuotaRings-Windows.exe](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Windows.exe)。安装后自动启动，并添加开始菜单快捷方式 | `%LOCALAPPDATA%\Programs\QuotaRings\QuotaRings.exe` |
| Android 9+ | 打开 [签名 APK](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Android.apk)，在应用内扫码连接 Mac 或 Windows | [应用与桌面小组件](Android/README.md) |
| iPhone · Scriptable | 在 Mac 点「连接手机… → iPhone → 隔空投送」，或下载 [独立脚本](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRingsGo.js)。存入 Scriptable 后用手机相机扫码。升级时覆盖同名脚本即可保留配对 | [中号主屏幕小组件](iOS/README.md) |
| HarmonyOS NEXT · API 20+ | 用 DevEco Studio 编译并为自己的测试设备签名，当前提供源码 | [应用与服务卡片](HarmonyOS/README.md) |

Mac 和 Windows 都按当前用户安装。首次打开时，系统可能要求确认发布者。

### Mac 首次安装提示

如果 macOS 提示 Apple 无法验证 **Install Quota Rings** 是否包含恶意软件，请先点 **完成（Done）**。当前安装器使用本地临时签名，未经 Apple 公证。这条提示表示系统无法完成验证，单凭提示无法判断文件是否安全。

1. **核对来源。** 请从[项目官网](https://quota.youshu-archive.com/#downloads)或 [GitHub Releases](https://github.com/Brandon030722/QuotaRings/releases) 下载安装包。在 GitHub 上找到同一版本的 `SHA256SUMS.txt`。
2. **校验原始 ZIP。** 打开「终端」运行以下命令，将输出的 SHA-256 与清单中 `QuotaRings-macOS.zip` 那一行逐字比对。如果文件名或下载位置不同，请换成实际路径。

   ```sh
   shasum -a 256 "$HOME/Downloads/QuotaRings-macOS.zip"
   ```

3. **仅在信任来源且校验值完全一致时继续。** 打开 **系统设置（System Settings）→ 隐私与安全性（Privacy & Security）**，向下滚动到「安全性」。找到 **Install Quota Rings**，点 **仍要打开（Open Anyway）** 并按提示确认。部分系统需先点「打开」（Open）。该选项通常在尝试打开后约一小时内可用。

如果校验值不符，或系统明确提示「将损坏你的电脑」「已损坏」或检测到恶意软件，**请停止安装**。无需关闭系统安全保护。

[Apple 安全提示说明](https://support.apple.com/zh-cn/102445) · [Apple「仍要打开」操作指引](https://support.apple.com/zh-cn/guide/mac-help/mh40617/mac)

### 首次启动

**只在 Mac 上使用**，首次出现「连接手机」时点左上角红色关闭键、按 Esc 或点「暂时跳过」。桌面四环会继续运行，下一次启动直接进入桌面。手机同步默认关闭。

在右键菜单取消勾选「开机自启动」即可关闭登录项。Mac 也能从菜单栏圆环切换。如果系统要求批准，请在「系统设置 → 通用 → 登录项与扩展」中允许打开。桌面自启动与已配对的手机后台同步可以分别开关。

**连接额度来源**，先在对应的桌面客户端登录。打开 Codex 或 Antigravity 使用一次，等待本机上报读数。要接入 Claude Code、API 余额或自定义网关，右键圆环打开「来源与额度」。点击有读数的环打开详情，长按查看重置倒计时。

## 桌面版检查更新

Mac 和 Windows 从 1.6.8 起都会在启动时静默检查，运行期间每 6 小时再次检查。已是最新版或后台请求失败时不弹窗。右键四环，选择 **「检查更新…」** 可随时查看结果。Mac 也可以用菜单栏圆环打开同一入口。

| 选择 | 结果 |
| --- | --- |
| 立即更新 | 下载并校验安装包，成功后替换程序并自动重启。检查和下载期间可取消。 |
| 稍后提醒 | 推迟这个版本的自动提醒 6 小时，期间重新打开应用也有效。关闭提示窗口有相同效果。 |
| 跳过此版本 | 停止这个版本的自动提醒。更高版本仍会提示，手动检查仍能安装跳过的版本。 |

更新只访问 GitHub 及其发布文件服务。两端都会检查 SHA-256 和发布签名，安装前保留旧程序。手动检查遇到网络错误可点「重试」。历史、网关配置、手机配对和同步任务均保存在安装目录之外。版本检查间隔与手机发送间隔互不影响。

**从旧版升级** · Mac 1.5.1 至 1.6.7 需手动检查一次，确认找到新版后旧客户端会直接下载安装并重启。Mac 1.5.0 及更早版本请下载 [Mac 安装包](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-macOS.zip)。Windows 1.6.6.0 及更早版本请先退出，再运行[新版安装包](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Windows.exe)。

## 从 Windows 连接手机

从 1.6.10 起，右键四环或系统托盘图标 → **连接手机同步…**。先安装 Android 应用、iPhone 脚本或自行编译的鸿蒙客户端。选择平台并生成配对码，手机确认后再关闭配对窗。配对链接含解密密钥，请勿截图外传。Windows 通过 DPAPI 在当前用户下保护配对密钥。收起悬浮窗后托盘进程继续同步，退出程序后停止发送。切换发送电脑需要用新电脑的配对码连接。

## 在 Android 上看四环

1. 安装 [Android APK](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Android.apk)。Mac 1.6 起，右键四环选 **「连接手机… → Android」**，可显示公开下载码。
2. Mac 点 **「生成配对码」** 或 **「显示配对码」**。用安卓应用的 **「扫描配对码」** 对准私密二维码，在手机上确认连接。已连接 iPhone 的用户可共用现有连接。
3. 手机点 **「添加到桌面」**，或在启动器的小组件列表选择 Quota Rings。轻触四环可查看时间和手动刷新。

Android 在前台每 5 分钟刷新。添加桌面组件后，每 5 分钟请求后台刷新，系统可能合并或延后执行。已有用户安装同一签名的新 APK 后打开一次应用即可沿用配对。[Android 图文教程](Android/README.md)

## 在 iPhone 上看四环

Mac 版内置配对引导和手机脚本。右键桌面四环或点菜单栏圆环，选择 **「连接手机… → iPhone」**。两个设备可以使用不同的 Apple 账户，配对后手机可以通过蜂窝网络接收读数。

![Mac 上的连接手机 引导，包含隔空投送、生成配对码和暂时跳过](iOS/images/mac-setup.png)

1. iPhone 安装并打开 [Scriptable](https://apps.apple.com/cn/app/scriptable/id1405459188)。在 Mac 引导中点「隔空投送」，把 `QuotaRingsGo.js` 存入手机「文件 → iCloud 云盘 → Scriptable」。
2. 在手机脚本列表里确认名称为 **QuotaRingsGo**。Mac 点「生成配对码」，用 iPhone 相机扫码，在 Scriptable 点「连接」。
3. 长按 iPhone 主屏幕空白处，添加中号 Scriptable 小组件。长按组件，选择「编辑小组件」。**Script** 选已配对的新版 **QuotaRingsGo**，**When Interacting** 选 **Run Script**，**Parameter** 留空。[有多个同名脚本时怎么选](iOS/README.md#widget-settings)

手机确认后，Mac 会通过 ntfy.sh 发送端到端加密的四环快照。脚本请求最早 5 分钟后刷新，iOS 可能延后执行。支持交互的扫码版可以轻点四环直接刷新。运行脚本可分别查看组件运行、Mac 发送和手动刷新的记录。[排查刷新延迟](iOS/README.md#只有手动刷新时才看到更新)。升级时用新版脚本覆盖手机上同名的 QuotaRingsGo.js，原有配对可以沿用。配对码包含私密连接信息，请只用自己的手机扫描。

中号四环的常规视图只显示图标、进度和读数。运行脚本可以查看更新时间，在「背景与磨砂」里可以选择自动背景、深色磨砂或使用本地壁纸截图。[调整磨砂与透光](iOS/README.md#背景与磨砂)

[手机图文教程与故障排查](iOS/README.md) · [单独下载扫码脚本](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRingsGo.js) · [完整手机包，含 iCloud 同步和网关直查](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-iOS.zip)

## Windows 首次连接

- **Antigravity** 在本机启动并登录后，应用会从本机 Hub 读取 Gemini 与 Claude / GPT 两个共享额度组。新安装默认放在第二、三环。点击详情中的模型名可查看同组模型。升级会保留已配置的环，右键可改选来源。
- **Claude Code** 右键选「来源与额度 → 连接 Claude Code 状态栏…」，确认后重启 Claude Code，开始一次对话。状态栏会自动上报当前模型和客户端提供的限额。已配置其他状态栏时会保留原命令。四环已满时，可右键指定某一环为「Claude Code · 订阅」。
- **CC Switch** 点击空环或右键选择一个位置，在来源下拉框选「CC Switch · 域名」，点击「测试并保存」。程序自动发现标准数据库中带单一 HTTPS 地址的 Codex 配置，按配置 ID 和地址读取密钥。最近模型和本机调用明细依赖 CC Switch 的代理日志。选用配置不会改变代理或切换供应商。

## 从圆环到模型明细

1. **连接网关**。Mac 右键卡片，选择「来源与额度 → 添加自定义网关…」。Windows 点击空环，选择「自定义网关」。
2. **测试读取**。填写 HTTPS 地址、密钥，保留「自动识别」并将查询路径留空。也可直接选用 CC Switch 的 Codex 配置。点击测试并保存。
3. **打开某一天**。点击网关圆环 →「每日用量」。移到柱子上看当天合计，点击柱子看按 Token 排序的模型列表。点返回可继续查看其他日期。

| Mac 每日用量 | Windows 单日模型明细 |
| --- | --- |
| ![演示数据的日期柱状图](docs/demo-days.png) | ![Windows 演示模型的 Token 和调用次数](docs/windows-models.png) |

两个示例均使用演示数据。柱状图显示最近 30 个有记录的日期，未上报的日期跳过。日期按网关时区归属，Windows 支持上海时区、UTC 和日志自带的时区偏移。[查看 Mac 单日明细](docs/demo-models.png)

### 为什么某天的模型合计可能小于当日总量？

网关给出的全天汇总和最近请求经常覆盖不同的时间范围。应用以每日汇总为准，逐条记录带有稳定请求标识、模型、时间和 Token 数的成功请求，并按来源、凭据、日期和请求标识去重。网关更正同一条记录时，本机更新原值。

- **明细与当日总量一致**表示调用次数和 Token 数两项都能对上。
- **部分明细**显示已取得的调用范围。网关只保留最近几条请求时，建议使用期间保持应用运行。离线期间已经滚出接口的明细可能无法补回。
- **仅本机代理记录**是两个桌面版的补充来源。某日没有网关逐笔数据时，可以显示所选 CC Switch 配置下成功代理请求的输入与输出之和。该来源单独标明，避免和网关重复计数。
- 当天只有汇总时显示汇总，缺失明细不会被猜分给某个模型。支持按日查看的网关需要返回 `daily_summaries` 或当日用量，以及带 `id`、`timestamp`、`model`、`status_code`、`total_tokens` 的 `recent_logs`。

## 桌面版功能

| 功能 | macOS | Windows |
| --- | --- | --- |
| 四个圆环、移动、置顶、手动刷新 | 支持 | 支持 |
| 关闭主窗收进托盘、全屏自动让开 | — | 支持 |
| 登录时自动打开，默认关闭 | 支持 | 支持 |
| 额度和余额趋势、按日模型明细 | SQLite 本地保存 | JSON 本地保存 |
| 模型花费、Token 明细、自填单价 | 支持 | 支持 |
| 今日 AI 账单、双语、图片导出和打印 | 支持 | 支持 |
| 完成气泡、隐藏标题、关闭提醒 | 支持 | 支持 |
| 自定义网关、DeepSeek、OpenRouter | 支持 | 支持 |
| Codex | 本地会话事件与账户查询 | 本机近期会话中的额度事件 |
| Antigravity、Claude Code、CC Switch | 支持 | 支持 |
| 长按倒计时、拖动换位、跟随最近模型 | 支持 | 支持 |
| 连接 iPhone 和 Android | 主程序内置 | 暂未提供 |
| 桌面失焦时切换柔白色 | 支持 | 暂未提供 |

**Mac** 在「桌面显示」里选择标准（344 × 164）、加宽（428 × 128）或紧凑（214 × 102），还可单独缩放。macOS 26 使用系统透明玻璃效果，早期系统使用磨砂材质。组件所在屏幕有普通窗口时，四环淡为柔白色，显示桌面后恢复彩色。应用根据可见窗口的位置、大小、层级和所属进程判断状态，无需录屏或辅助功能权限。

拖动卡片可移动，按住 ⌘ 拖动圆环可换位。长按约 0.4 秒查看重置倒计时。在多周期圆环上滚动可切换周期。点开详情后，点击大圆环切换已用与剩余，点击重置时间切换倒计时和具体日期。详情卡的「… → 更换此环」可以指定来源。右键或点菜单栏图标可配置外观、大小和最近模型跟随。

**Windows** 拖动卡片移动，按住 Ctrl 拖动圆环换位。悬停显示来源，长按约 0.4 秒查看倒计时，滚轮切换周期。单击圆环打开独立详情窗，点大环切换已用与剩余，点时间切换倒计时和日期，图钉可固定详情。按 Esc 收起。右键可选择来源、调整宽度、置顶或启用「最近使用的模型排在首位」。

### 数据刷新

- Mac 和 Windows 以约 5 分钟为目标间隔同步手机。读数有变化时发送，重复读数通常每 10 分钟补发一次。中转每天限发 250 条，余量紧张时按服务器返回的额度和重置时间降频，并预留 5 条供配对和手动操作。手机的刷新计时独立于电脑，实际显示可能更晚。需要立刻查看时，先在 Mac 的「连接手机…」点「立即同步」，再到手机手动刷新。[ntfy 服务限制](https://docs.ntfy.sh/publish/#limitations)
- Mac 的 Codex 每约 1.5 秒检查本地增量，并周期性核对账户。Antigravity 前台或活跃时约 4 秒，其余时间约 15 秒。Google 组内模型共享额度。Claude Code 通过状态栏上报。启用时会征求确认，并只在 `~/.claude/settings.json` 没有其他状态栏命令时注册。移动或卸载前可在同一菜单断开。
- Mac 的自定义网关按近期活动约 10–45 秒刷新，DeepSeek 和 OpenRouter 约 60 秒。Windows 正常读取时约每 2 秒检查 Codex 和 Claude Code 的本机事件，每 4–15 秒查看 Antigravity，每 10–45 秒刷新网关。实际更新还取决于网络、服务结算和上报精度。
- 趋势可切换 1 小时、6 小时、24 小时、7 天和 30 天。相同读数最多每分钟采样一次，间隔超过 5 分钟会断开曲线。30 天是图表回看范围，磁盘上的历史继续保存。

## 自定义接口

支持 Bearer Token 和 `x-api-key`。自动识别依次尝试选定地址下的 `/api/stats`、`/api/usage/token/`、`/v1/usage`、`/user/balance` 和 `/api/v1/credits`。测试只发送读取请求，保存后只查询检测成功的路径。地址末尾的 `/v1` 会自动去除。如果网关只开放聊天接口，需要向管理员索取只读额度接口及认证方式。

例如网关的 `/api/account/quota` 返回下面的 JSON。

```json
{ "data": { "spent": 20, "limit": 100 } }
```

选「已用量 / 总额度」，查询路径填 `/api/account/quota`，数值字段填 `data.spent`，总额字段填 `data.limit`，圆环会显示剩余 80%。总额可以直接填固定数字。也可以读取剩余百分比、剩余量与总额、人民币余额或美元余额。数组下标从 0 开始，例如 `data.0.remaining`。

## 历史、凭据与卸载

| 平台 | 历史位置 | 凭据 |
| --- | --- | --- |
| macOS | `~/Library/Application Support/QuotaRings/History.sqlite3`，右键进入「偏好设置」可在访达中显示 | 手动密钥存入钥匙串。选择 CC Switch 时按配置 ID 和地址只读获取凭据 |
| Windows | `%LOCALAPPDATA%\QuotaRings\Data\` | 手动密钥由 Windows DPAPI 按当前用户和地址加密。CC Switch 密钥按需只读获取 |

历史会记录时间、数值、模型名、请求标识的摘要及统计信息。桌面版还保存可用的 Token 分类和费用来源。对话标题仅用于本机气泡，不写入历史或手机同步数据。聊天正文、原始接口响应和明文密钥不会写入历史。额度查询禁止重定向。网关凭据变更会切换历史序列。移除配置或卸载后历史文件仍保留，备份时请先退出应用。

卸载前，请取消「开机自启动」。Windows 如已移除应用，可按 Win + R，输入 `shell:startup`，删除自己的 Quota Rings 快捷方式。在右键菜单可断开 Claude Code 状态栏并移除手动密钥配置。扫码同步用户先打开「连接手机… → 停止同步」，再在安卓应用选「断开这台手机」，或在 iPhone 脚本内选「断开并清除手机读数」。使用过 iCloud 文件夹同步的用户请另行运行 `Sync-iPhone.command` 并输入 **2**。退出应用后，Mac 可将应用移入废纸篓，Windows 可移除安装目录和开始菜单里的 Quota Rings 快捷方式。

## 签名、协议与许可

<p>
  <a href="Sources/MacUpdate.swift"><img alt="Mac 更新使用 Ed25519" src="https://img.shields.io/badge/Mac%20Updates-Ed25519-287a59?style=flat-square"></a>
  <a href="Android/signing-cert.sha256"><img alt="Android APK Signature Scheme v3" src="https://img.shields.io/badge/Android-APK%20Signature%20v3-33795a?style=flat-square"></a>
  <a href="iOS/Remote/Transport.swift"><img alt="ChaCha20-Poly1305" src="https://img.shields.io/badge/Mobile%20Sync-ChaCha20--Poly1305-286c92?style=flat-square"></a>
  <a href="https://github.com/Brandon030722/QuotaRings/releases/latest/download/SHA256SUMS.txt"><img alt="SHA-256 校验清单" src="https://img.shields.io/badge/Checksums-SHA--256-526479?style=flat-square"></a>
</p>

| 核验项目 | 如何核对 |
| --- | --- |
| 下载完整性 | 将文件的 SHA-256 与同一版本的 [校验清单](https://github.com/Brandon030722/QuotaRings/releases/latest/download/SHA256SUMS.txt) 对照。 |
| Mac 应用内更新 | 内置公钥验证 [Ed25519 签名](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-macOS.zip.sig)，并检查包内版本、应用标识和代码签名。 |
| Windows 应用内更新 | 内置公钥验证 [P-256 发布签名](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Windows.exe.sig)，并核对安装包 SHA-256 和程序版本。 |
| Android 发布身份 | 使用 `apksigner verify --verbose --print-certs QuotaRings-Android.apk`，对照 [签名证书 SHA-256](Android/signing-cert.sha256)。 |
| 手机同步 | Mac 和 Windows 使用 ChaCha20-Poly1305 加密，手机在本地验证消息并解密。中转服务可见网络地址、发送时间和随机频道名。[同步协议](iOS/Remote/Transport.swift) · [Android 解密](Android/src/app/quotarings/Relay.java) |
| 项目许可 | 项目原创代码采用 [MIT](LICENSE)，允许修改、商用和再分发，须保留版权与许可声明。 |

APK 使用项目自签名证书。Mac 安装包采用本地临时签名，未经 Apple 公证。Windows 安装包未使用商业代码签名。上面的徽章对应构建结果、签名机制与协议实现。品牌图标和商标归各自权利人所有。Android 内含 [ZXing Core · Apache-2.0](Android/assets/ZXing-LICENSE.txt)，手机脚本内含 @noble/ciphers 的 MIT 声明。

## 从源码构建

Android 需要 JDK 17、Android SDK 35 和 Build Tools 35.0.0。运行 `bash Android/build.sh debug` 生成测试安装包，运行 `bash Android/build.sh unsigned` 生成待签名包。详见 [Android 构建说明](Android/README.md)。

Mac 源码构建需要支持 Swift 6 的 Xcode 命令行工具、Node.js 和 npm。首次构建会将固定版本的 esbuild 和 @noble/ciphers 安装到 `.build/go-deps`，并将解密库打进手机脚本。发布的安装包已包含运行所需的资源。

```sh
make check       # 本机历史、手机缓存、加密互通和篡改检测
make run         # 本机构建并启动
make phone       # .build/QuotaRingsGo.js 和 .build/QuotaRings-iOS.zip
make package     # 生成 Mac 通用安装包和手机包，均在 .build 目录
```

发布 Mac 更新时，使用持有发布密钥的 Mac 执行 `make package`，再执行 `make sign-update`。将 `QuotaRings-macOS.zip` 和同目录下的 `QuotaRings-macOS.zip.sig` 一同上传 GitHub Release，并在校验清单中列出两份文件。正式标签使用 `v主版本.次版本.修订号`，与安装器和应用的版本对应。更新器会核对 GitHub 上的 SHA-256、Ed25519 签名、应用标识和版本，缺少签名或验证失败会停止安装。

发布 Windows 更新时，把 Windows 测试机验证过的 EXE 放到 `.build/`，执行 `.build/sign-update --windows 1.6.13 .build/QuotaRings-Windows.exe`，将版本参数换为实际的三段程序版本。把 EXE 与同名 `.sig` 一起加入发布和 SHA-256 清单。沿用旧 Windows 包时同时沿用它的签名。独立维护者首次用 `.build/sign-update --windows-public-key` 生成公钥，写入 `Windows/UpdateKey.txt`，并将 `Windows/DesktopUpdate.cs` 的仓库地址换为自己的地址后重新构建。

签名工具从当前用户的 macOS 钥匙串读取发布密钥。独立维护分支的发布者可用 `make .build/sign-update` 编译工具，执行 `.build/sign-update --public-key` 创建或读取自己的签名密钥并输出公钥。首次打包前将公钥写入 `Info.plist` 的 `UpdatePublicKey`，并把 `Sources/MacUpdate.swift` 的仓库地址改为自己的仓库。已经安装的客户端仅信任内置公钥。

已登录 Codex 和 Antigravity 时可运行 `make live` 查询本机客户端。[Windows 构建](Windows/README.md)需要 .NET SDK、.NET Framework 4.8 Developer Pack 和 Node.js。在 PowerShell 中执行下列命令。

```powershell
./Windows/build.ps1
```

生成的安装程序位于 `.build/QuotaRings-Windows.exe`。Windows 工作流用合成数据验证密钥加密、模型汇总、去重、重启读取、三种本机来源、模型花费、完成气泡和安装启动。运行 `node Tests/widget.mjs` 可离线检查手机脚本的额度计算、过期读数和缓存。此测试使用模拟的 Scriptable 接口，真机布局和刷新仍取决于 iOS。

[更新记录](CHANGELOG.md) · [Codex App Server](https://developers.openai.com/codex/app-server/) · [Claude Code 状态栏](https://code.claude.com/docs/en/statusline) · [DeepSeek 余额](https://api-docs.deepseek.com/api/get-user-balance/) · [OpenRouter 余额](https://openrouter.ai/docs/api/api-reference/credits/get-remaining-credits) · [OpenAI 标志来源](https://openai.com/brand/)
