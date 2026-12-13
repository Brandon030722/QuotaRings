# 桌面更新、贴边、模型花费与任务提醒

适用于 Quota Rings macOS 1.6.8 和 Windows 1.6.8.0。已经配对的手机可继续使用 Android 1.6.3 或 iPhone 1.6.2，无需更换脚本或重新配对。

## 如何升级

- 已装 Mac 1.5.1 至 1.6.7 的用户可以右键四环，点「检查更新…」直接升级。更早的 Mac 版本和旧版 Windows 请先退出，再运行一次[新版安装包](https://github.com/Brandon030722/QuotaRings/releases/latest)。
- 从 1.6.8 起，每次启动及运行期间每 6 小时，应用都会向 GitHub 检查正式版。当前版本已是最新或网络不可用时，自动检查不会弹窗。想主动确认结果，可以随时右键四环，点「检查更新…」。
- 看到新版本后，点「立即更新」才会下载、校验、安装并重启。点「稍后提醒」后，6 小时内重新启动也不会重复提示同一版本。「跳过此版本」只跳过这一版的自动提示，手动检查仍能找到它。
- 校验失败时不会安装。请检查网络后重试，或从正式发布页下载。更新前无需断开手机连接。

## Mac 自动避让

把四环拖到日历、电池等小组件旁边。碰到边缘后继续沿边拖，四环会贴着空位滑动。左右贴边转为竖排时，会按竖排尺寸重新找空位。整条边放不下时优先在同一屏幕恢复自由横排。关闭「保持置顶」可以让普通窗口盖住四环。

- 右键四环 →「桌面显示」→「自动避让桌面小组件」。默认开启，和边缘吸附分别控制。按住 Option 可以精细摆放，同时保留避让。
- 如果把原生小组件移到四环上，松手后通常在下一轮桌面检查时让位，约两秒。重启、切换屏幕、缩放时也会重新检查。只移动四环，原生小组件位置不变。
- 识别依据是系统桌面小组件宿主的可见窗口边界。四环是独立的桌面应用，无法占用系统的组件网格。普通应用、桌面图标和无法识别的第三方悬浮窗不参与避让。系统版本、桌面显示设置和剩余空间会影响效果。检测不截屏，不保存或上传其他组件的位置或内容。
- Windows 保留原有桌面层级。官网用日历模拟 Mac 的避让行为，演示不会读取电脑桌面。

## 把四环贴在桌面边缘

拖住卡片移向屏幕边缘。玻璃会向边缘拉伸，松手后收回。贴在左右时，四个环按原顺序从上到下排列，图标和数字始终朝上。沿着边缘拖动可以挪位置。向屏幕中间拉开再松手，四环会展开。贴在上方或下方时保持横排。

| 操作 | Mac | Windows |
| --- | --- | --- |
| 选定一条边或恢复自由横排 | 右键 → 桌面显示 → 贴边位置 | 右键 → 贴边位置 |
| 让普通窗口盖住四环 | 在「桌面显示」中取消「保持置顶」 | 右键取消「保持置顶」 |
| 临时跳过吸附 | 按住 Option 拖动，先松鼠标 | 按住 Alt 拖动，先松鼠标 |
| 调换两环的位置 | 按住 Command 拖到目标环 | 按住 Ctrl 拖到目标环 |

长期自由放置可取消「靠近屏幕边缘自动吸附」。多屏时以鼠标所在屏幕的可用区域为准。卡片外缘距离边界约 32 个逻辑点内会吸住，向内拉到约 54 点时松脱，这样沿边移动时不易误脱。重启会记住位置。开启系统减少动态效果后，布局直接切换。

## 看一笔钱花在了哪里

![Windows 模拟明细，人民币实扣与美元估算分别显示](windows-costs.png)

1. 左键点要查看的圆环。详情里的 **今日花费** 显示当天金额和来源。
2. 点 **今日花费**，在「今天」「近 7 天」「近 30 天」之间切换。各模型按 Token 总量排列。点模型名可以展开普通输入、输出、缓存读取与写入。
3. 点 **设单价**，选择 USD 或 CNY，填每 100 万 Token 的输入和输出价。缓存项留空会沿用输入价，填 0 表示该项免费。保存后同一台电脑上同名模型的可估算历史会重新计算，已有实扣和网关金额保持原值。
4. 需要回到内置价时选 **编辑单价 → 恢复默认**。网关的「每日用量」还可以逐日查看。

例如某个模型一天有 10,000 个普通输入、2,000 个输出、2,000 个缓存读取 Token，三个单价分别为 3 元、20 元、0.5 元。按 `(10000 × 3 + 2000 × 20 + 2000 × 0.5) ÷ 1000000`，会显示 **自定估算 ¥0.0710**。如果网关明确返回这笔请求已扣 0.33 元，该笔显示 **实扣 ¥0.3300**。

### 怎么读金额

| 界面文字 | 含义 |
| --- | --- |
| 实扣 | 数据源明确返回了已扣费金额及币种。明确的 0 元也保留。 |
| 网关折算 | 网关提供了一般费用字段。它可能按网关的计价表折算，不能据此确认账户实际扣款。 |
| 自定估算 | 按你在这台电脑上为该模型保存的固定单价计算。 |
| API 估算 | 按内置的标准文本 API 价估算同等 Token 的成本。订阅用户不会因看到这个金额而多付一笔钱。 |
| 代理估算 | 以上信息不足时，展示 CC Switch 提供的有效估价。 |
| 部分 / 暂无法计价 | 有明细缺失、缺少单价或只有总量。未计价的记录不会被当作 0 元。只有总 Token 时，可以把四个单价设成同一个数，按总量估算。 |

- 每笔按上表顺序选一个金额。按币种和来源分别汇总，不换汇。网关给出日金额时，顶部按日金额汇总，模型行仍只统计有明细的请求。两者可能不相等。
- 本地工具和代理可能看到同一请求，**不要把不同圆环的金额直接相加**。对话可能发出多次模型请求，「次调用」也可能多于气泡次数。
- Codex 的输入含缓存命中，计算时先扣出缓存。Claude Code 和 Antigravity 的独立缓存项单独计算。输出已包含的推理 Token 不再加一次。
- 余额、Credit 和订阅额度百分比本身无法推算单个模型的费用。只有余额的 DeepSeek 等账户需通过提供明细的网关查看模型花费。

### 内置价从哪里来

两端共用 [ModelRates.tsv](../ModelRates.tsv)，2026-12-13 整理了 44 个模型 ID 的标准文本参考价。价格随安装包更新。自定义单价只在本机生效，按模型名匹配，忽略大小写。

- [OpenAI API](https://developers.openai.com/api/docs/pricing/) 和 [GPT-5.4 模型说明](https://developers.openai.com/api/docs/models/gpt-5.4) 提供标准文本、缓存与长输入计费依据。
- [Anthropic](https://platform.claude.com/docs/en/about-claude/pricing) 的缓存写入采用短时缓存参考价。[Google Gemini](https://ai.google.dev/gemini-api/docs/pricing) 采用付费标准档。[阿里云百炼](https://help.aliyun.com/zh/model-studio/model-routing) 采用人民币文本参考价。
- [DeepSeek](https://api-docs.deepseek.com/quick_start/pricing) 按可用的请求时间区分普通价与高峰价。按 UTC 周一至周五 01:00–04:00 和 06:00–10:00 近似高峰，未扣除中国法定节假日。
- 内置估算在有数据时应用相应的输入长度分档。没有独立写入价格的模型按输入价近似。估算未包含工具调用、缓存存储时长、多模态、优先服务、订阅折扣、税费或历史价格变化。对账请以厂商账单为准。

## 任务跑完时

![使用模拟标题的 Mac 气泡](demo-task.png)

右键四环 → **任务完成气泡**。默认选择「显示对话名」，也可以选「仅显示模型」「关闭提醒」或「预览气泡」。共享屏幕时建议选「仅显示模型」。切换模式会立即收起正在展示和排队的提醒。

- 气泡指向对应的来源圆环，约 4 秒后自行消失，不抢键盘焦点。几项任务同时结束时依次出现。来源没排进当前四环时在组件中间显示，不给其他圆环错误指向。
- 名字超过 15 个字符时保留前 14 个并加省略号。缺少标题、标题有换行、链接或疑似敏感片段时改用模型名。过滤无法识别所有私人信息。
- 一轮对话以可确认的结束事件为准。启动前的历史记录、迟到超过 90 秒的事件、重复事件、后台子代理和普通 HTTP 成功响应都不会触发完成提醒。

| 来源 | 能确认的结束信号 | 用量覆盖 |
| --- | --- | --- |
| Codex | 主会话成功的 `task_complete` 或 `turn_completed`，排除已取消、已失败的轮次 | 读取本机用量增量，合并重复累计值。索引可用时查最近 30 天内最多 128 个活跃主会话。 |
| Claude Code | 主会话的 `end_turn` 或 `stop_sequence` | 按消息 ID 记录分类 Token。工具调用可以产生费用，单次工具调用不会冒泡。 |
| Antigravity | 主任务空闲、正常结束、无后续工具调用，且最终回复步骤已完成 | 读取本机 Hub 提供的模型用量。首次按每段对话最近 50 个步骤起步，随后增量追踪，较早步骤可能缺失。 |
| 自定义网关 | 成功的请求携带唯一轮次标识和明确的完成状态 | 按请求 ID 去重。只有滚动日志时标为部分记录，已关联的 CC Switch 可在整天缺少网关明细时辅助补充。 |

这些统计只覆盖电脑能读到的记录。日志被清理、只在浏览器中聊天、应用未运行、工具不提供用量或没有结束标记时可能缺失。价格表不会通过发起收费模型调用来补数据。

## 给自定义网关加上明细和提醒

沿用原有的额度或余额接口即可。以下示例用「剩余百分比」和字段 `remaining`，同时在返回对象顶层给出可选的 `recent_logs` 和 `daily_summaries`。示例中的时间、名称和金额均为虚构数据。

```json
{
  "remaining": 73,
  "currency": "CNY",
  "timezone": "Asia/Shanghai",
  "daily_summaries": [
    { "date": "2026-12-13", "total_tokens": 14000, "request_count": 1, "charged_cny": 0.33 }
  ],
  "recent_logs": [
    {
      "id": "request-1",
      "timestamp": "2026-12-13T10:30:00+08:00",
      "model": "Nova",
      "status_code": 200,
      "usage": { "input_tokens": 12000, "cached_input_tokens": 2000, "output_tokens": 2000 },
      "charged_cny": 0.33,
      "conversation_id": "example",
      "turn_id": "turn-1",
      "turn_status": "completed",
      "conversation_title": "整理本周用量"
    }
  ]
}
```

- 统计模型需要成功的 2xx 状态码、稳定的请求 ID、时间、模型名，以及 `total_tokens` 或可拆分的输入和输出。示例采用缓存计入输入的格式。字段可以放在 `usage` 内或请求行上。
- 实扣字段支持 `charged_usd`、`charged_cny`、`billed_cost_usd`、`billed_cost_cny`，也可使用带明确币种的 `charged_amount` 或 `billed_cost`。普通 `cost`、`total_cost` 等按网关折算处理。建议始终提供 `currency`。
- 仅在整轮结束的最后一条记录附上非空字符串 `turn_id` 和 `turn_status: "completed"`。`conversation_id` 与 `conversation_title` 可选。存在错误或 `is_subagent: true` 时不会提醒。不要用每次 HTTP 返回来模拟整轮结束。

## 存储与验证

Mac 账单沿用 `~/Library/Application Support/QuotaRings/History.sqlite3`，自定义价格放在应用偏好设置中。Windows 使用 `%LOCALAPPDATA%\QuotaRings\Data\`，价格保存在 `model-rates-v1.json`。升级保留已有历史，缺少分类 Token 的旧记录不能追溯补全。新账单不写入聊天正文、对话标题或完整日志路径。手机保持原有的四环同步，不同步账单、价格和气泡标题。

在 Mac 上运行 `make desktop-demo`，然后运行 `mkdir -p .build/widget-check && .build/QuotaRingsTest.app/Contents/MacOS/QuotaRingsTest --widget-check "$PWD/.build/widget-check"`，可以用模拟读数在当前桌面验证拖动、松手、改尺寸和重新开启避让。测试只导出自己的示例卡片。没有可见系统组件时会报告跳过。

演示与自动化测试使用合成读数和标题。Mac 已实测四个圆环、混合币种、自定单价与恢复、长标题、连续完成、取消、隐藏、关闭和屏幕角落布局。Windows 业务测试覆盖 60 项场景，并单独验证了 15,000 条合成记录的存取。WPF 渲染、安装与覆盖升级在 [Windows 工作流](https://github.com/Brandon030722/QuotaRings/actions/workflows/windows.yml)中验证。

- Mac 在项目根目录运行 `make check`。`make desktop-demo` 生成使用合成记录的独立测试应用。
- 装有 Python 3 和 .NET 8 SDK 时，在项目根目录运行 `python3 Tests/windows-business.py`。测试使用临时目录和合成数据库，覆盖费用、计价顺序、去重、失败过滤与标题隐私。它不测试 WPF 或 Windows 的凭据保护。
- Windows 安装时先右键退出旧版，再双击新安装文件。要在 Windows 验证 WPF 界面，准备好 Python、.NET Framework 4.8 引用程序集和 .NET SDK。以下 PowerShell 命令会在独立目录生成演示数据库和截图，不必安装应用。

```powershell
.\Windows\build.ps1
$preview = New-Item -ItemType Directory -Path (Join-Path $PWD ".build\preview-$([guid]::NewGuid())")
python Tests/windows_fixture.py (Join-Path $preview.FullName "switch-fixture.db")
$screen = Join-Path $preview.FullName "Windows-widget.png"
$test = Start-Process .\.build\QuotaRings-Windows.exe -ArgumentList "--verify `"$screen`"" -Wait -PassThru
if ($test.ExitCode -ne 0) { throw "验收失败，请检查截图目录中的 .error 文件" }
```
