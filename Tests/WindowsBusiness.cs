using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Runtime.InteropServices;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QuotaRings
{
    class UserQA
    {
        static string root = Environment.GetEnvironmentVariable("QR_FAKE"), co = Path.Combine(root, "codex"),
                      cl = Path.Combine(root, "claude");
        static DateTimeOffset started = DateTimeOffset.UtcNow.AddSeconds(-30);
        static DateTimeOffset now = DateTimeOffset.UtcNow;
        static int passed, failed;
        static int Main()
        {
            WindowsEdge.Run();
            Storage.Folder = Path.Combine(root, "app");
            WindowsReceipt.Run();
            WindowsUpdates.Run();
            SwitchDb.FileName = Path.Combine(root, "switch.db");
            if (!OperatingSystem.IsWindows())
            {
                var sqlite = OperatingSystem.IsMacOS() ? "/usr/lib/libsqlite3.dylib" : "libsqlite3.so.0";
                NativeLibrary.SetDllImportResolver(
                    typeof(SwitchDb).Assembly,
                    (lib, asm, search) => lib == "winsqlite3.dll" ? NativeLibrary.Load(sqlite) : IntPtr.Zero);
            }
            Antigravity.ShowNames = false;
            foreach (var a in new Action[] { CodexCases, ClaudeCases, Reports, HubCases, PriceCases, TitleCases, BillingCorrections,
                                             LargeLogCases, SwitchCases, CustomGateway, PhoneSyncCases })
            {
                try
                {
                    a();
                }
                catch (Exception ex)
                {
                    failed++;
                    Console.WriteLine("EXCEPTION " + a.Method.Name + " " + ex.GetType() + " " + ex.StackTrace);
                }
            }
            Console.WriteLine("RESULT pass=" + passed + " failed=" + failed);
            return failed;
        }
        static void Check(bool ok, string name)
        {
            if (ok)
                passed++;
            else
                failed++;
            Console.WriteLine((ok ? "OK " : "FAIL ") + name);
        }
        static string Json(object obj) => Storage.Json().Serialize(obj);
        static Map ToMap(object obj) => Storage.Json().Deserialize<Map>(Json(obj));
        static string Ts(int s) => now.AddSeconds(s).ToString("O");
        static string Event(string type, string id, int s = 0, object info = null, string status = null)
        {
            var p = new Map { ["type"] = type, ["turn_id"] = id, ["info"] = info };
            if (status != null)
                p["status"] = status;
            return Json(new { timestamp = Ts(s), type = "event_msg", payload = p }) + "\n";
        }
        static string Ctx(string model, string id) => Json(new { timestamp = Ts(-1), type = "turn_context",
                                                                 payload = new { turn_id = id, model } }) +
                                                      "\n";
        static object Info(int n) => new {
            total_token_usage = new { input_tokens = n * 12000, cached_input_tokens = n * 2000, output_tokens = n * 2000,
                                      reasoning_output_tokens = n * 1000 },
            last_token_usage = new { input_tokens = 12000, cached_input_tokens = 2000, output_tokens = 2000,
                                     reasoning_output_tokens = 1000 }
        };
        static void CodexCases()
        {
            var f = new ConversationScanner(co, cl);
            var alerts = new CompletionFilter(started);
            var main = Path.Combine(co, "sessions/rollout-0.jsonl");
            var child = Path.Combine(co, "sessions/rollout-1.jsonl");
            var other = Path.Combine(co, "sessions/rollout-2.jsonl");
            File.AppendAllText(main, Event("task_complete", "old", -40) + Event("task_started", "a") +
                                         Ctx("gpt-5.4", "a") + Event("token_count", "a", 0, Info(1)) +
                                         Event("token_count", "a", 0, Info(1)));
            File.AppendAllText(child, Event("task_complete", "nested"));
            var a = f.Scan(true, now);
            Check(!alerts.Take(a.Finished, now).Any(), "初次启动不补旧气泡，排除子代理和工具前记录");
            var data = new Archive();
            ConversationChanges.Apply(data, a.Usage["codex"]);
            var day = data.Days.Values.Single();
            Check(day.Tokens == 14000 && day.Requests == 1, "缓存已包含在输入、推理已包含在输出，重复累计量不二次计费");
            Check(day.Models(new RateBook()).Single().Spend.Label(1) == "API 估算 $0.0555",
                  "gpt-5.4 手算价格 10000普通输入+2000缓存+2000输出");
            var done = Event("task_complete", "a");
            File.AppendAllText(main, done.Substring(0, done.Length - 2));
            var mid = f.Scan(true, now);
            Check(!mid.Finished.Any(), "半行数据不误报完成");
            File.AppendAllText(main, done.Substring(done.Length - 2) + done);
            File.AppendAllText(other,
                               Event("task_started", "c") + Ctx("gpt-5.3-codex", "c") + Event("task_complete", "c"));
            var records = f.Scan(true, now);
            var seen = alerts.Take(records.Finished, now).ToList();
            Check(seen.Count == 2 && !alerts.Take(records.Finished, now).Any(),
                  "并发两个任务，各一次，完成行重复和重放不再播");
            var first = seen.FirstOrDefault(t => t.Model == "gpt-5.4");
            Check(first != null && first.Text(BubbleMode.Title).StartsWith("「库存趋势核对") &&
                      first.Text(BubbleMode.Title).EndsWith("…」任务跑完"),
                  "中文超长标题省略");
            Check(first != null && first.Text(BubbleMode.Model) == "gpt-5.4 任务跑完", "仅模型模式不泄露名称");
            File.AppendAllText(main, Event("task_started", "b") + Ctx("gpt-5.3-codex", "b") +
                                         Event("token_count", "b", 0, Info(2)) + Event("task_complete", "b") +
                                         Event("task_started", "d") + Event("turn_aborted", "d") +
                                         Event("task_complete", "d") + Event("task_complete", "e", 0, null, "failed"));
            var b = f.Scan(false, now);
            Check(b.Finished.Count == 1 && b.Finished[0].Name == null && b.Finished[0].Model == "gpt-5.3-codex",
                  "第二轮换模型、取消和失败过滤、隐藏时不采集标题");
            ConversationChanges.Apply(data, b.Usage["codex"]);
            Check(day.Tokens == 28000 && day.Requests == 2 && day.Models().Count() == 2, "切换模型后的增量归给当前模型");
            Storage.Save("recent", data);
            var loaded = Storage.Load("recent", new Archive());
            var re = new ConversationScanner(co, cl).Scan(true, now);
            Check(!ConversationChanges.Apply(loaded, re.Usage["codex"]) && loaded.Days.Values.Single().Tokens == 28000,
                  "重启后重扫完整日志不重计历史");
            Check(!File.ReadAllText(Path.Combine(Storage.Folder, "recent.json")).Contains("库存") &&
                      !File.ReadAllText(Path.Combine(Storage.Folder, "recent.json")).Contains("rollout-"),
                  "存档不含原始标题和日志路径");
        }
        static string Claude(string id, string reason, bool side = false, bool expanded = false, bool apierror = false)
        {
            var usage = new { input_tokens = 10000, cache_creation_input_tokens = 2000, cache_read_input_tokens = 4000,
                              output_tokens = 1000 };
            var message = new { model = "claude-sonnet-4-6",
                                id = id,
                                type = "message",
                                role = "assistant",
                                content = new[] { new { type = "text", text = "模拟正文绝不显示" } },
                                stop_reason = reason,
                                usage = usage };
            if (expanded)
                return Json(new { parentUuid = Guid.NewGuid(), isSidechain = side, userType = "external",
                                  cwd = "C:\\Workspaces\\ProjectA\\components\\nested-folder\\worktree-06",
                                  sessionId = Guid.NewGuid(), version = "2.1.92", gitBranch = "feature/desktop-costs",
                                  slug = "helpful-wonderful-sea", message, type = "assistant", uuid = Guid.NewGuid(),
                                  timestamp = Ts(0), isApiErrorMessage = apierror }) +
                       "\n";
            return Json(new { type = "assistant", isSidechain = side, timestamp = Ts(0), message,
                              isApiErrorMessage = apierror }) +
                   "\n";
        }
        static void ClaudeCases()
        {
            var f = new ConversationScanner(co, cl);
            var path = Path.Combine(cl, "projects/project/one.jsonl");
            File.WriteAllText(path, Json(new { type = "custom-title", customTitle = "重绘工作台" }) + "\n" +
                                        Claude("C1", "tool_use") + Claude("C2", null));
            var a = f.Scan(true, now);
            Check(!a.Finished.Any(t => t.Source == "claude") && a.Usage["claude"].Count == 1,
                  "Claude 外部工具调用只计费，流式未结束不弹");
            File.AppendAllText(path, Claude("C2", "end_turn") + Claude("C3", "end_turn", true) +
                                         Claude("C4", "end_turn", false, false, true) + Claude("C5", "max_tokens"));
            var b = f.Scan(true, now);
            Check(b.Finished.Count == 1 && b.Finished[0].Name == "重绘工作台",
                  "Claude 终止时提示，子代理、错误、达到 token 限制排除");
            var spend = new RateBook().Resolve(b.Usage["claude"].First().Call);
            Check(spend.Label() == "API 估算 $0.0537", "Claude 读取、写入和普通输入独立计价");
            File.AppendAllText(path, Claude("C6", "end_turn", false, true));
            var c = f.Scan(true, now);
            Check(c.Finished.Count == 1 && c.Usage.ContainsKey("claude"),
                  "Claude 含完整 metadata、assistant 字段靠后的标准日志仍触发并计费");
            File.AppendAllText(path, Claude("C7", "end_turn"));
            var d = f.Scan(false, now);
            Check(d.Finished.Count == 1 && d.Finished[0].Name == null, "Claude 隐藏标题设置生效");
            File.AppendAllText(path, Claude("C8", "end_turn"));
            var e = f.Scan(true, now);
            Check(e.Finished.Count == 1 && e.Finished[0].Name == "重绘工作台",
                  "重新允许标题后本对话再次显示已存在的名字");
        }

        static object Log(string id, string model, int code, int tok, double? charged = null,
                          double? cost = null) => new { id,
                                                        model,
                                                        status_code = code,
                                                        total_tokens = tok,
                                                        timestamp = Ts(0),
                                                        prompt_tokens = 10000,
                                                        completion_tokens = tok - 10000,
                                                        cached_tokens = 500,
                                                        charged_usd = charged,
                                                        cost = cost,
                                                        currency = "CNY" };
        static void Reports()
        {
            var date = now.ToString("yyyy-MM-dd");
            var samples = new object[] { Log("1", "gpt-5.4", 200, 12000, 0.01, 44),
                                         Log("2", "Gemini 4 Neon (High)", 200, 12000, null, 1.45),
                                         Log("2", "Gemini 4 Neon (High)", 200, 12000, null, 1.45),
                                         Log("3", "my-own-model", 200, 14000), Log("4", "gpt-5.4", 500, 50000) };
            var map = ToMap(new { current_user = new { daily_limit = 1000000 }, timezone = "UTC", current_date = date,
                                  today_used_tokens = 38000, today_requests = 3, recent_logs = samples });
            var p = new Profile { Server = "https://example.invalid", Name = "自用测试" };
            var a = new Archive();
            a.Apply(Sources.Decode(p, map));
            a.Apply(Sources.Decode(p, map));
            var day = a.Days[date];
            Check(day.Calls.Count == 3 && day.Calls.Values.Sum(c => c.Tokens) == 38000, "滚动请求去重、排除 HTTP 500");
            var prices = RateBook.Load();
            prices.Set("gpt-5.4", new ModelRate { Currency = "CNY", Input = 42, Output = 24, Cached = 2, Written = 10 });
            var rows = day.Models(prices).ToList();
            Check(rows.First(v => v.Name == "gpt-5.4").Spend.Label(1) == "实扣 $0.0100",
                  "明确实际扣费高于普通 cost 和自填单价");
            Check(rows.First(v => v.Name.StartsWith("Gemini")).Spend.Label(1) == "网关折算 ¥1.45", "网关折算与实扣分开");
            Check(rows.First(v => v.Name == "my-own-model").Spend.Label(1) == "暂无法计价", "未知价模型不显示零元");
            var initial = new SpendPeriod(a, prices, 1, now);
            Check(initial.Partial && initial.Totals == "部分 · 实扣 $0.0100 · 网关折算 ¥1.45",
                  "混合币种和缺失报价不相加，显示部分");
            prices.Set("my-own-model",
                       new ModelRate { Currency = "CNY", Input = 10, Output = 20, Cached = 2, Written = 10 });
            prices = RateBook.Load();
            var revalued = new SpendPeriod(a, prices, 1, now);
            Check(!revalued.Partial && revalued.Totals == "实扣 $0.0100 · 网关折算 ¥1.45 · 自定估算 ¥0.1760",
                  "自定义报价持久化重算，用缓存单价");
            prices.Set("my-own-model", null);
            Check(new SpendPeriod(a, RateBook.Load(), 1, now).Partial, "恢复默认清除覆盖价");
            day.Reported = new Money { Currency = "CNY", Value = 4.56, Origin = Money.Charged };
            Check(new SpendPeriod(a, prices, 1, now).Title == "实扣 ¥4.56", "日总额优先，不叠加已有明细");
            Storage.Save("api", a);
            var reloaded = Storage.Load("api", new Archive());
            Check(new SpendPeriod(reloaded, prices, 1, now).Title == "实扣 ¥4.56", "保存重启后当日总额不变");
        }
        static void HubCases()
        {
            var summary = ToMap(new { status = "CASCADE_RUN_STATUS_IDLE",
                                      latestExecutorTerminationReason = "EXECUTOR_TERMINATION_REASON_NO_TOOL_CALL",
                                      summary = "计划本周日程", lastModifiedTime = Ts(0),
                                      trajectoryMetadata = new { nestingDepth = 0 } });
            var step =
                ToMap(new { type = "CORTEX_STEP_TYPE_PLANNER_RESPONSE", status = "CORTEX_STEP_STATUS_DONE",
                            metadata = new { generatorModel = "G4", executionId = "e1", completedAt = Ts(0),
                                             modelUsage = new { model = "gemini-4-neon", messageId = "m1",
                                                                inputTokens = 1200, cacheReadTokens = 2000,
                                                                outputTokens = 800, thinkingOutputTokens = 400 } } });
            var groups = new Dictionary<string, Archive> { { "gemini", new Archive() } };
            var names = new Dictionary<string, string> { { "G4", "Gemini 4 Neon (High)" } };
            Action<ConversationChanges> consume = (v) =>
                v.Hub("hub-1", summary, new List<Map> { step }, names, true, groups);
            var a = new ConversationChanges();
            consume(a);
            consume(a);
            Check(new CompletionFilter(started).Take(a.Finished, now).Count() == 1,
                  "Antigravity 结束且无继续调用时只弹一次");
            ConversationChanges.Apply(groups["gemini"], a.Usage["gemini"]);
            var day = groups["gemini"].Days.Values.Single();
            Check(day.Tokens == 4000 && day.Requests == 1, "重叠 Hub 分段不重复，思考 token 不重复计入");
            Check(day.Models(new RateBook()).Single().Spend.Label(1) == "API 估算 $0.0159",
                  "Gemini 变体模型归到对应价目");
            summary["status"] = "CASCADE_RUN_STATUS_RUNNING";
            var running = new ConversationChanges();
            consume(running);
            Check(running.Finished.Count == 0, "Antigravity 还在跑不报完成");
            summary["status"] = "CASCADE_RUN_STATUS_IDLE";
            summary["killed"] = true;
            var killed = new ConversationChanges();
            consume(killed);
            Check(!killed.Finished.Any(), "Antigravity 按停止后不报完成");
            summary["killed"] = false;
            summary["trajectoryMetadata"] = ToMap(new { nestingDepth = 1 });
            var nested = new ConversationChanges();
            consume(nested);
            Check(!nested.Finished.Any() && !nested.Usage.Any(), "Antigravity 嵌套子代理不冒泡");
        }
        static void PriceCases()
        {
            var p = new RateBook();
            var call = new UsageCall { Model = "gpt-5.4", Tokens = 900 };
            Check(p.Resolve(call) == null, "仅有总 token 不虚构输入输出比例");
            p.Set(call.Model, new ModelRate { Currency = "USD", Input = 4, Cached = 4, Written = 4, Output = 4 }, false);
            Check(p.Resolve(call).Label() == "自定估算 $0.0036", "统一单价可计仅有总 token 的旧记录");
            call.Bill = new UsageBill { Reported = new Money { Origin = Money.Charged, Currency = "CNY", Value = 0 } };
            Check(p.Resolve(call).Label() == "实扣 ¥0.00", "零元实扣优先");
            var test = new UsageCall { Model = "gpt-5.4", Tokens = 282000,
                                       Bill = new UsageBill { Parts = new TokenParts { Input = 275000, Cached = 5000,
                                                                                       Output = 2000 } } };
            Check(Math.Abs(new RateBook().Resolve(test).Value - 1.4225) < 1e-8, "超长上下文按输入和输出分级计费");
            var counts = new Dictionary<string, DailyUsage>();
            foreach (int i in new[] { 0, 6, 7, 29, 30 })
                counts[now.AddDays(-i).ToString("yyyy-MM-dd")] =
                    new DailyUsage { Tokens = 0, Requests = 0,
                                     Reported = new Money { Currency = "CNY", Value = 1, Origin = Money.Charged } };
            var a = new Archive { Days = counts, Zone = "UTC" };
            Check(new SpendPeriod(a, p, 1, now).Title == "实扣 ¥1.00" &&
                      new SpendPeriod(a, p, 7, now).Title == "实扣 ¥2.00" &&
                      new SpendPeriod(a, p, 30, now).Title == "实扣 ¥4.00",
                  "今天/近 7 天/近 30 天边界");
        }
        static void TitleCases()
        {
            Check(TurnDone.ShortName("第一行\n第二行") == null && TurnDone.ShortName("https://example.invalid") == null,
                  "多行与链接标题回退");
            var t = new TurnDone("codex", "gpt-5.4", "短标题", now, "t");
            Check(t.Text(BubbleMode.Title) == "「短标题」任务跑完", "短标题不截断");
            var longName = "把首页的导航栏和个人资料页都重新布局，并为每种分辨率分别设计字号";
            Check(TurnDone.ShortName(longName)?.EndsWith("…") == true, "正常中文长标题缩短");
            Check(TurnDone.ShortName("implement_async_user_profile_validation")?.EndsWith("…") == true,
                  "普通连续英文代码式标题可缩短");
            Check(TurnDone.ShortName(new string('篇', 201))?.EndsWith("…") == true, "极长中文任务名可缩短");
        }
        static void BillingCorrections()
        {
            var date = now.ToString("yyyy-MM-dd");
            var p = new Profile { Server = "https://example.invalid", Name = "自用测试" };
            var first = ToMap(new { current_user = new { daily_limit = 1000000 }, timezone = "UTC", current_date = date,
                                    today_used_tokens = 12000, today_requests = 1,
                                    recent_logs = new[] { Log("known", "gpt-5.4", 200, 12000, 0.33, 44) } });
            var second = ToMap(new { current_user = new { daily_limit = 1000000 }, timezone = "UTC", current_date = date,
                                     today_used_tokens = 12000, today_requests = 1,
                                     recent_logs = new[] { Log("known", "gpt-5.4", 200, 12000, null, null) } });
            var a = new Archive();
            a.Apply(Sources.Decode(p, first));
            a.Apply(Sources.Decode(p, second));
            Check(new SpendPeriod(a, new RateBook(), 1, now).Title == "实扣 $0.3300",
                  "同一请求第二次上报无金额时保留已有实扣");
            a.Apply(Sources.Decode(p, first));
            var corrections = ToMap(new { current_user = new { daily_limit = 1000000 }, timezone = "UTC",
                                          current_date = date, today_used_tokens = 12000, today_requests = 1,
                                          recent_logs = new[] { Log("known", "gpt-5.4", 200, 12000, 0.41, 40) } });
            a.Apply(Sources.Decode(p, corrections));
            Check(new SpendPeriod(a, new RateBook(), 1, now).Title == "实扣 $0.4100", "同一请求真实扣费变更允许更正");
            var estimated = ToMap(new { current_user = new { daily_limit = 1000000 }, timezone = "UTC",
                                        current_date = date, today_used_tokens = 12000, today_requests = 1,
                                        recent_logs = new[] { Log("known", "gpt-5.4", 200, 12000, null, 40) } });
            a.Apply(Sources.Decode(p, estimated));
            Check(new SpendPeriod(a, new RateBook(), 1, now).Title == "实扣 $0.4100",
                  "同一请求后续只含估算时保留真实扣费");
            var dayFirst =
                ToMap(new { current_user = new { daily_limit = 1000000 }, timezone = "UTC", current_date = date,
                            today_used_tokens = 12000, today_requests = 1,
                            daily_summaries =
                                new[] { new { date = date, total_tokens = 12000, request_count = 1, charged_usd = 0.7 } },
                            today_cost = 15.65, currency = "CNY" });
            Check(new SpendPeriod(Sources.Decode(p, dayFirst), new RateBook(), 1, now).Title == "实扣 $0.7000",
                  "同日汇总已有实扣，today_cost 折算不能覆盖");
            var data = ToMap(new { current_user = new { daily_limit = 1000000 }, timezone = "UTC", current_date = date,
                                   today_used_tokens = 12000, today_requests = 1, today_cost = 3.21 });
            Check(new SpendPeriod(Sources.Decode(p, data), new RateBook(), 1, now).Title == "暂无法计价",
                  "未声明人民币美元不擅自定币种");
            var call = new UsageCall {
                Model = "deepseek-flash", Tokens = 13000,
                Bill = new UsageBill { Parts = new TokenParts { Input = 10000, Output = 2000, Cached = 1000 },
                                       At = DateTimeOffset.Parse("2026-12-14T09:59:00+08:00").ToUnixTimeSeconds() }
            };
            var cost = new RateBook();
            Check(Math.Abs(cost.Resolve(call).Value - 0.005406) < 1e-8, "工作日高峰时段翻倍");
            call.Bill.At = DateTimeOffset.Parse("2026-12-14T12:00:00+08:00").ToUnixTimeSeconds();
            Check(Math.Abs(cost.Resolve(call).Value - 0.002703) < 1e-8, "工作日非高峰时段标准价");
            var rates = new RateBook();
            rates.Set("test", new ModelRate { Currency = "USD", Input = -1, Cached = 5, Written = 0, Output = 1 }, false);
            Check(rates.Override("test") == null, "拒绝负价格");
            rates.Set("test", new ModelRate { Currency = "USD", Input = Double.NaN, Cached = 5, Written = 0, Output = 1 },
                      false);
            Check(rates.Override("test") == null, "拒绝非法价格");
        }
        static void CustomGateway()
        {
            var profile = new Profile { Mode = 1, Field = "remaining", Server = "https://example.invalid", Series = "demo" };
            var row = ToMap(new { timestamp = Ts(0), status_code = 200, model = "gpt-5.4", id = 5, conversation_title="标题只留内存",
                                  usage = new { input_tokens = 10000, output_tokens = 2000 } });
            var data = new Map { ["remaining"] = 73, ["timezone"] = "UTC", ["recent_logs"] = new [] {row} };
            var first = Sources.Decode(profile,data);
            Check(first.CompletedTurns.Count == 0, "单个 API 调用不报完成");
            row["turn_status"]="completed";
            row["turn_id"]="turn-1";
            Antigravity.ShowNames = true;
            var done = Sources.Decode(profile,data);
            Check(done.CompletedTurns.Single().Name == "标题只留内存", "网关明确标出已结束的轮次才显示对话名");
            Check(!Storage.Json().Serialize(done).Contains("标题只留内存"), "网关不保存会话名");
            first.Apply(done);
            Check(new SpendPeriod(first,new RateBook(),1,now).Title == "部分 · API 估算 $0.0550", "缺少全天汇总标为部分明细");
        }
        static void LargeLogCases()
        {
            string path = Path.Combine(co, "sessions/rollout-0.jsonl");
            var f = new ConversationScanner(co, cl);
            f.Scan(false, now);
            File.AppendAllText(
                path, Json(new { type = "response_item",
                                 payload = new { type = "function_call_output", output = new string('x', 3500000) } }) +
                          "\n" + Event("task_started", "huge") + Ctx("gpt-5.4", "huge") +
                          Event("token_count", "huge", 0, Info(3)) + Event("task_complete", "huge"));
            var a = f.Scan(true, now);
            Check(a.Finished.Count == 1 && a.Usage["codex"].Single().Call.Tokens == 14000,
                  "大于 2 MB 的工具输出后仍能读取计费和完成事件");
            File.WriteAllText(path, Event("task_started", "new") + Ctx("gpt-5.4", "new") +
                                        Event("token_count", "new", 0, Info(1)) + Event("task_complete", "new"));
            var b = f.Scan(true, now);
            Check(b.Finished.Count == 1 && b.Usage["codex"].Single().Call.Tokens == 14000, "日志截断更新后自动重新扫描");
        }
        static void SwitchCases()
        {
            var date = now.ToString("yyyy-MM-dd");
            var profile = new Profile { Server = "https://example.invalid", Name = "模拟代理", SwitchId = "my-gateway" };
            var data = new Archive { Zone = "UTC" };
            data.Days[date] = new DailyUsage { Tokens = 29000, Requests = 2 };
            SwitchDb.Supplement(profile, data);
            var day = data.Days[date];
            Check(day.Local && day.Calls.Count == 2 && day.Calls.Values.Sum(x => x.Tokens) == 29000,
                  "代理过滤其他账号和错误请求，正确区分缓存包含与额外计费");
            Check(day.Models(new RateBook()).First(m => m.Name == "custom-b").Spend.Label(1) == "代理估算 $0.3100",
                  "未知模型仅有代理报价时清楚标注来源");
            var remote = ToMap(new { current_user = new { daily_limit = 1000000 }, timezone = "UTC", current_date = date,
                                     today_used_tokens = 29000, today_requests = 2,
                                     recent_logs = new[] { Log("known", "gpt-5.4", 200, 12000, 0.33, 44) } });
            data.Apply(Sources.Decode(profile, remote));
            var usage = new SpendPeriod(data, new RateBook(), 1, now);
            Check(!day.Local && day.Calls.Count == 1 && usage.Partial && usage.Title == "部分 · 实扣 $0.3300",
                  "网关滚动明细出现后只保留同一天更可靠的来源，不重复计费并标注缺失");
        }
        static byte[] HexBytes(string hex)
        {
            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return bytes;
        }
        static void PhoneSyncCases()
        {
            // 1. RFC 8439 Section 2.8.2 官方 AEAD 向量验证与防篡改
            byte[] key = HexBytes("808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9f");
            byte[] nonce = HexBytes("070000004041424344454647");
            byte[] aad = HexBytes("50515253c0c1c2c3c4c5c6c7");
            byte[] plain = System.Text.Encoding.ASCII.GetBytes(
                "Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.");
            byte[] expectedCipher = HexBytes(
                "d31a8d34648e60db7b86afbc53ef7ec2a4aded51296e08fea9e2b5a736ee62d63dbea45e8ca9671282fafb69da92728b1a71de0a9e060b2905d6a5b67ecd3b3692ddbd7f2d778b8c9803aee328091b58fab324e4fad675945585808b4831d7bc3ff4def08e4b7a9de576d26586cec64b6116");
            byte[] expectedTag = HexBytes("1ae10b594f09e26a7e902ecbd0600691");
            byte[] output = ChaCha20Poly1305.Encrypt(key, nonce, plain, aad);
            Check(output.Take(expectedCipher.Length).SequenceEqual(expectedCipher) &&
                      output.Skip(expectedCipher.Length).SequenceEqual(expectedTag),
                  "RFC 8439 ChaCha20-Poly1305 加密与认证标签匹配");
            Check(ChaCha20Poly1305.Decrypt(key, nonce, output, aad).SequenceEqual(plain),
                  "RFC 8439 ChaCha20-Poly1305 解密还原");
            byte[] tampered = (byte[])output.Clone();
            tampered[10] ^= 1;
            bool rejected = false;
            try { ChaCha20Poly1305.Decrypt(key, nonce, tampered, aad); }
            catch (System.Security.Cryptography.CryptographicException) { rejected = true; }
            Check(rejected, "密文篡改 1 bit 即被认证标签拒绝");

            // 2. Snapshot 构造、openRouter 驼峰转换、空字段省略与隐私隔离
            long nowSec = Sources.Now;
            var slots = new[]
            {
                Profile.Builtin("codex"),
                new Profile { Server = "https://openrouter.ai", Name = "OpenRouter" },
                new Profile { Server = "https://api.deepseek.com", Name = "DeepSeek" },
                null
            };
            var values = new[]
            {
                new Archive { Unit = "%", Value = 84, Updated = nowSec - 20, ResetAt = nowSec + 3600 },
                new Archive { Unit = "$", Value = 12.34, Updated = nowSec - 10 },
                new Archive { Unit = "¥", Value = 56.78, Updated = nowSec - 5 },
                new Archive()
            };
            var snapshot = SyncSnapshot.FromDesktop(slots, values, new[] { 0, 1, 2, 3 });
            string plainJson = snapshot.ToJson(nowSec);
            Check(plainJson.Contains("\"openRouter\"") && !plainJson.Contains("\"openrouter\""),
                  "OpenRouter 图标名规范化为协议驼峰 openRouter");
            Check(!plainJson.Contains("null") && !plainJson.Contains("sk-"),
                  "快照 JSON 省略 null 字段且不含敏感内容");

            var link = new RelayLink();
            string qrg = snapshot.Encrypt(link, nowSec);
            string envelope = Json(new { @event = "message", topic = "qrg_" + link.Channel, message = qrg });
            var parsed = SyncSnapshot.DecryptEnvelope(envelope, link, nowSec);
            Check(parsed.Rings[0].Icon == "codex" && Math.Abs(parsed.Rings[0].Level.Value - 0.84) < 1e-6 &&
                      parsed.Rings[1].Icon == "openRouter" && parsed.Rings[1].Unit == "USD" &&
                      parsed.Rings[2].Icon == "deepseek" && parsed.Rings[2].Unit == "CNY" &&
                      !parsed.Rings[3].Level.HasValue,
                  "Windows 快照端到端加解密往返一致");

            // 3. 速率控制与降频策略
            var plentiful = SyncBudget.Parse("\"requests\";r=59;t=1, \"messages\";r=240;t=36000", nowSec);
            var delivery = new DeliveryRecord
            {
                Fingerprint = snapshot.Fingerprint(),
                Sent = nowSec - 300,
                BudgetRemaining = plentiful.Remaining,
                BudgetReset = plentiful.Reset
            };
            Check(!delivery.ShouldSend(snapshot.Fingerprint(), nowSec), "指纹未变在 5 分钟时不重复推送");
            Check(delivery.ShouldSend("changed-fingerprint", nowSec), "预算充足且指纹变更在 5 分钟时立即推送");
            var tight = SyncBudget.Parse("\"requests\";r=59;t=1, \"messages\";r=40;t=36000", nowSec);
            delivery.BudgetRemaining = tight.Remaining;
            delivery.BudgetReset = tight.Reset;
            Check(!delivery.ShouldSend("changed-fingerprint", nowSec), "预算紧张时按剩余配额自动拉长间隔降频");
            delivery.BudgetRemaining = 5;
            Check(!delivery.ShouldSend("changed-fingerprint", nowSec), "仅剩 5 条保底预算时停止自动推送");

            // 4. QR 码生成（涵盖长配对 URI Version >= 7）
            string uri = link.PairingUriWithChallenge(Guid.NewGuid().ToString("N"));
            var qr = QrCode.EncodeText(uri);
            Check(qr.Version >= 7 && qr.GetModule(0, 0) && !qr.GetModule(1, 1) && qr.GetModule(3, 3) &&
                      qr.GetModule(8, qr.Size - 8),
                  "长配对二维码定位符、暗模块与版本信息有效");
        }
    }
}
