# Quota Rings

用四个圆环查看 Codex、Antigravity、Claude Code 和 API 网关的剩余额度。点开某一天，能看到每个模型消耗的 Token 和成功调用次数。趋势和明细保存在本机。

[**Mac 一键安装**](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-macOS.zip)　·　[**Windows 一键安装**](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Windows.exe)　·　[**iPhone 图文教程**](iOS/README.md)　·　[发布记录与 SHA-256](https://github.com/Brandon030722/QuotaRings/releases/latest)

| macOS 实际渲染 | Windows 实际渲染 |
| --- | --- |
| ![Mac 四环](docs/demo-rings.png) | ![Windows 四环](docs/windows-rings.png) |

两张截图使用相同的演示读数。默认宽度 428，紧凑模式宽度 214。Windows 使用系统桌面合成器提供背景模糊，卡片边缘带渐变高光。桌面背景和系统透明效果会影响实际观感，系统缺少模糊支持时显示灰色底板。

## 安装和首次启动

| 平台 | 如何安装 | 安装位置 |
| --- | --- | --- |
| macOS 14+ · Apple 芯片和 Intel | 解压 ZIP，双击 **Install Quota Rings.app**。安装器会关闭本用户目录中正在运行的旧版，替换后自动打开 | `~/Applications/QuotaRings.app` |
| Windows 10/11 · .NET Framework 4.8 | 双击 **QuotaRings-Windows.exe**。安装后自动启动，并添加开始菜单快捷方式。更新前右键圆环退出旧版 | `%LOCALAPPDATA%\Programs\QuotaRings\QuotaRings.exe` |

**只在 Mac 上使用**，首次出现「连接 iPhone」时点左上角红色关闭键、按 Esc 或点「暂时跳过」。桌面四环会继续运行，下一次启动直接进入桌面。手机同步默认关闭。

**连接额度来源**，先在对应的桌面客户端登录。打开 Codex 或 Antigravity 使用一次，等待本机上报读数。要接入 Claude Code、API 余额或自定义网关，右键圆环选择来源。点击有读数的环打开详情，长按查看重置倒计时。

两个安装包都按当前用户安装。Mac 包使用本地临时签名，未通过 Apple 公证。Windows 包未使用商业代码签名。首次打开时，系统可能要求确认发布者。请核对 Release 附带的 `SHA256SUMS.txt`。如 macOS 提示无法验证开发者，可在确认来源后使用「系统设置 → 隐私与安全性 → 仍要打开」。[Apple 首次打开说明](https://support.apple.com/zh-cn/102445)

## Mac 检查更新

从 Mac 1.5.1 起，右键桌面四环，或点击菜单栏圆环，选择 **「检查更新…」**。应用会查询这个仓库的最新正式版。发现更高版本后会自动下载安装包和签名，通过验证后覆盖安装并重启。检查和下载时可以取消。网络异常时可点「重试」。

这个入口由用户手动触发。更新请求只访问 GitHub 和它的发布文件下载服务。历史、网关配置和手机配对保存在应用包外。更新期间如有独立的后台同步任务，会继续按原计划运行。

**从旧版升级**。如果菜单里已有「检查更新…」，直接点击即可。公开的 1.5.0（构建 5）和更早版本请先[下载 Mac 安装包](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-macOS.zip)，解压并双击 **Install Quota Rings.app**。通过源码构建时，也请使用安装器将应用装入当前用户的「应用程序」文件夹。

## 在 iPhone 上看四环

Mac 版内置配对引导和手机脚本。右键桌面四环或点菜单栏圆环，选择 **「连接 iPhone…」**。两个设备可以使用不同的 Apple 账户，配对后手机可以通过蜂窝网络接收读数。

![Mac 上的连接 iPhone 引导，包含隔空投送、生成配对码和暂时跳过](iOS/images/mac-setup.png)

1. iPhone 安装并打开 [Scriptable](https://apps.apple.com/cn/app/scriptable/id1405459188)。在 Mac 引导中点「隔空投送」，把 `QuotaRingsGo.js` 存入手机「文件 → iCloud 云盘 → Scriptable」。
2. 在手机脚本列表里确认名称为 **QuotaRingsGo**。Mac 点「生成配对码」，用 iPhone 相机扫码，在 Scriptable 点「连接」。
3. 长按 iPhone 主屏幕空白处，添加中号 Scriptable 小组件。长按组件，选择「编辑小组件」，将脚本设为 **QuotaRingsGo**。

手机确认后，Mac 在登录和联网期间每 10 分钟向 ntfy.sh 发送一次端到端加密的四环快照。iOS 决定实际刷新时间。配对码包含私密连接信息，请只用自己的手机扫描。已经用独立版 Quota Rings Go 配对的用户可直接在主程序中管理原连接。

[手机图文教程与故障排查](iOS/README.md) · [单独下载扫码脚本](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRingsGo.js) · [完整手机包，含 iCloud 同步和网关直查](https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-iOS.zip)

## Windows 首次连接

- **Antigravity** 在本机启动并登录后，应用会从本机 Hub 读取 Gemini 与 Claude / GPT 两个共享额度组。新安装默认放在第二、三环。点击详情中的模型名可查看同组模型。升级会保留已配置的环，右键可改选来源。
- **Claude Code** 右键选「连接 Claude Code 状态栏…」，确认后重启 Claude Code，开始一次对话。状态栏会自动上报当前模型和客户端提供的限额。已配置其他状态栏时会保留原命令。四环已满时，可右键指定某一环为「Claude Code · 订阅」。
- **CC Switch** 点击空环或右键选择一个位置，在来源下拉框选「CC Switch · 域名」，点击「测试并保存」。程序自动发现标准数据库中带单一 HTTPS 地址的 Codex 配置，按配置 ID 和地址读取密钥。最近模型和本机调用明细依赖 CC Switch 的代理日志。选用配置不会改变代理或切换供应商。

## 从圆环到模型明细

1. **连接网关**。Mac 右键卡片，选择「添加自定义网关…」。Windows 点击空环，选择「自定义网关」。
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
| 额度和余额趋势、按日模型明细 | SQLite 本地保存 | JSON 本地保存 |
| 自定义网关、DeepSeek、OpenRouter | 支持 | 支持 |
| Codex | 本地会话事件与账户查询 | 本机近期会话中的额度事件 |
| Antigravity、Claude Code、CC Switch | 支持 | 支持 |
| 长按倒计时、拖动换位、跟随最近模型 | 支持 | 支持 |
| iPhone 扫码同步 | 主程序内置 | 暂未提供 |

**Mac** 默认宽度为 428 点。拖动卡片可移动，按住 ⌘ 拖动圆环可换位。长按约 0.4 秒查看重置倒计时。在多周期圆环上滚动可切换周期。点开详情后，点击大圆环切换已用与剩余，点击重置时间切换倒计时和具体日期。详情卡的「… → 更换此环」可以指定来源。右键或点菜单栏图标可配置外观、大小和最近模型跟随。

**Windows** 拖动卡片移动，按住 Ctrl 拖动圆环换位。悬停显示来源，长按约 0.4 秒查看倒计时，滚轮切换周期。单击圆环打开独立详情窗，点大环切换已用与剩余，点时间切换倒计时和日期，图钉可固定详情。按 Esc 收起。右键可选择来源、调整宽度、置顶或启用「最近使用的模型排在首位」。

### 数据刷新

- Mac 的 Codex 每约 1.5 秒检查本地增量，并周期性核对账户。Antigravity 前台或活跃时约 8 秒，其余时间约 45 秒。Google 组内模型共享额度。Claude Code 通过状态栏上报。启用时会征求确认，并只在 `~/.claude/settings.json` 没有其他状态栏命令时注册。移动或卸载前可在同一菜单断开。
- Mac 的自定义网关按近期活动约 10–45 秒刷新，DeepSeek 和 OpenRouter 约 60 秒。Windows 正常读取时约每 2 秒检查 Codex 和 Claude Code 的本机事件，每 8 秒查看 Antigravity，每 10–45 秒刷新网关。实际更新还取决于网络、服务结算和上报精度。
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
| macOS | `~/Library/Application Support/QuotaRings/History.sqlite3`，右键可在访达中显示 | 手动密钥存入钥匙串。选择 CC Switch 时按配置 ID 和地址只读获取凭据 |
| Windows | `%LOCALAPPDATA%\QuotaRings\Data\` | 手动密钥由 Windows DPAPI 按当前用户和地址加密。CC Switch 密钥按需只读获取 |

历史会记录时间、数值、模型名、请求标识的摘要及统计信息。聊天内容、原始接口响应和明文密钥不会写入历史。网络请求禁止重定向。网关凭据变更会切换历史序列。移除配置或卸载后历史文件仍保留，备份时请先退出应用。

卸载前，可在右键菜单断开 Claude Code 状态栏并移除手动密钥配置。扫码同步用户先打开「连接 iPhone… → 停止同步」，再在手机脚本内选「断开并清除手机读数」。使用过 iCloud 文件夹同步的用户请另行运行 `Sync-iPhone.command` 并输入 **2**。退出应用后，Mac 可将应用移入废纸篓，Windows 可移除安装目录和开始菜单里的 Quota Rings 快捷方式。

## 从源码构建

Mac 源码构建需要支持 Swift 6 的 Xcode 命令行工具、Node.js 和 npm。首次构建会将固定版本的 esbuild 和 @noble/ciphers 安装到 `.build/go-deps`，并将解密库打进手机脚本。发布的安装包已包含运行所需的资源。

```sh
make check       # 本机历史、手机缓存、加密互通和篡改检测
make run         # 本机构建并启动
make phone       # .build/QuotaRingsGo.js 和 .build/QuotaRings-iOS.zip
make package     # 生成 Mac 通用安装包和手机包，均在 .build 目录
```

发布 Mac 更新时，使用持有发布密钥的 Mac 执行 `make package`，再执行 `make sign-update`。将 `QuotaRings-macOS.zip` 和同目录下的 `QuotaRings-macOS.zip.sig` 一同上传 GitHub Release，并在校验清单中列出两份文件。正式标签使用 `v主版本.次版本.修订号`，与安装器和应用的版本对应。更新器会核对 GitHub 上的 SHA-256、Ed25519 签名、应用标识和版本，缺少签名或验证失败会停止安装。

签名工具从当前用户的 macOS 钥匙串读取发布密钥。独立维护分支的发布者可用 `make .build/sign-update` 编译工具，执行 `.build/sign-update --public-key` 创建或读取自己的签名密钥并输出公钥。首次打包前将公钥写入 `Info.plist` 的 `UpdatePublicKey`，并把 `Sources/MacUpdate.swift` 的仓库地址改为自己的仓库。已经安装的客户端仅信任内置公钥。

已登录 Codex 和 Antigravity 时可运行 `make live` 查询本机客户端。Windows 需要 .NET SDK 和 .NET Framework 4.8 Developer Pack。在 PowerShell 中执行下列命令。

```powershell
./Windows/build.ps1
```

生成的安装程序位于 `.build/QuotaRings-Windows.exe`。Windows 工作流用合成数据验证密钥加密、模型汇总、去重、重启读取、三种本机来源、五个界面和安装启动。运行 `node Tests/widget.mjs` 可离线检查手机脚本的额度计算、过期读数和缓存。此测试使用模拟的 Scriptable 接口，真机布局和刷新仍取决于 iOS。

[更新记录](CHANGELOG.md) · [Codex App Server](https://developers.openai.com/codex/app-server/) · [Claude Code 状态栏](https://code.claude.com/docs/en/statusline) · [DeepSeek 余额](https://api-docs.deepseek.com/api/get-user-balance/) · [OpenRouter 余额](https://openrouter.ai/docs/api/api-reference/credits/get-remaining-credits) · [OpenAI 标志来源](https://openai.com/brand/)
