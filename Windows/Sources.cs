using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QuotaRings
{
    static class Sources
    {
        static readonly HttpClient Http = new HttpClient(new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false
        }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 8 * 1024 * 1024 };

        public static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); } }

        public static string Normalize(string input)
        {
            var url = input.Trim().TrimEnd('/');
            if (!url.Contains("://")) url = "https://" + url;
            Uri parsed;
            if (!Uri.TryCreate(url, UriKind.Absolute, out parsed) || parsed.Scheme != "https"
                || parsed.UserInfo != "" || parsed.Query != "" || parsed.Fragment != "" || url.Contains("\\"))
                throw new InvalidDataException("请使用不含账号和参数的 HTTPS 地址");
            return url.EndsWith("/v1") ? url.Substring(0, url.Length - 3) : url;
        }

        public static async Task<Archive> Fetch(Profile profile)
        {
            if (profile.Local)
            {
                if (profile.Provider == "claude") return await Task.Run(() => ClaudeStatus.Load());
                if (profile.Provider == "partner" || profile.Provider == "gemini")
                    return await Antigravity.Read(profile.Provider);
                return await Task.Run(() => LocalCodex());
            }
            var server = Normalize(profile.Server);
            var automatic = profile.Mode == 0 && String.IsNullOrEmpty(profile.Route);
            var routes = automatic ? new[] { "/api/stats", "/api/usage/token/", "/v1/usage", "/user/balance", "/api/v1/credits" }
                                   : new[] { profile.Route };
            var key = profile.Key();
            if (String.IsNullOrWhiteSpace(key) || key.Any(Char.IsWhiteSpace)) throw new InvalidDataException("请检查密钥");
            var series = Storage.Hash(server + "\n" + key);
            foreach (var route in routes)
            {
                if (String.IsNullOrEmpty(route) || !Regex.IsMatch(route, @"^/[a-zA-Z0-9_~./-]+\z")
                    || route.StartsWith("//") || route.Contains(".."))
                    throw new InvalidDataException("填写以 / 开头的额度查询路径");
                using (var req = new HttpRequestMessage(HttpMethod.Get, server + route))
                {
                    req.Headers.Add(profile.ApiHeader ? "x-api-key" : "Authorization", profile.ApiHeader ? key : "Bearer " + key);
                    using (var response = await Http.SendAsync(req))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            var code = (int)response.StatusCode;
                            if (automatic && new[] { 401, 403, 404, 405 }.Contains(code)) continue;
                            throw new InvalidDataException("额度查询失败 · HTTP " + code);
                        }
                        var text = await response.Content.ReadAsStringAsync();
                        try
                        {
                            var result = Decode(profile, Storage.Json().Deserialize<Map>(text));
                            if (!String.IsNullOrEmpty(profile.SwitchId))
                            {
                                profile.Series = series;
                                SwitchDb.Supplement(profile, result);
                            }
                            profile.Route = route;
                            return result;
                        }
                        catch (ArgumentException) { if (!automatic) throw; }
                        catch (InvalidDataException) { if (!automatic) throw; }
                    }
                }
            }
            throw new InvalidDataException("请检查密钥或指定额度查询路径和字段");
        }

        internal static object Field(object node, string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return null;
            foreach (var key in path.Split('.'))
            {
                var dict = node as Map;
                var list = node as System.Collections.IList;
                int index;
                if (dict != null && dict.TryGetValue(key, out node)) continue;
                if (list == null || !Int32.TryParse(key, out index) || index < 0 || index >= list.Count) return null;
                node = list[index];
            }
            return node;
        }

        internal static IEnumerable<Map> Rows(Map map, string path)
        {
            return (Field(map, path) as System.Collections.IList ?? new object[0]).OfType<Map>();
        }

        internal static double? Number(object value)
        {
            double result;
            if (!Double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out result) || Double.IsNaN(result) || Double.IsInfinity(result)) return null;
            return result;
        }

        internal static long? Count(object map, string path)
        {
            var n = Number(Field(map, path));
            if (!n.HasValue || n < 0 || n > 1000000000000000 || Math.Truncate(n.Value) != n) return null;
            return (long)n.Value;
        }

        static double Required(object map, string path)
        {
            var n = Number(Field(map, path));
            if (!n.HasValue) throw new InvalidDataException("额度字段缺失");
            return n.Value;
        }

        static double Remaining(double used, double limit)
        {
            if (limit <= 0 || used < 0) throw new InvalidDataException("缺少有效额度上限");
            return Math.Max(0, 100 * (1 - used / limit));
        }

        public static Archive Decode(Profile p, Map obj)
        {
            var a = new Archive { Updated = Now, Label = "剩余额度" };
            if (p.Mode != 0)
            {
                double value = Required(obj, p.Field);
                if (p.Mode == 2 || p.Mode == 3)
                {
                    var limit = Number(p.Limit) ?? Required(obj, p.Limit);
                    value = Remaining(p.Mode == 2 ? value : limit - value, limit);
                }
                if (p.Mode == 4 || p.Mode == 5) a.Unit = p.Mode == 4 ? "¥" : "$";
                a.Value = value;
            }
            else if (Field(obj, "current_user.daily_limit") != null || Field(obj, "current_user.daily_credit_limit") != null)
            {
                if (Object.Equals(Field(obj, "is_logged_in"), false) || Object.Equals(Field(obj, "current_user.is_disabled"), true))
                    throw new InvalidDataException("网关未授权");
                var tokenLimit = Number(Field(obj, "current_user.daily_limit")) ?? 0;
                var creditLimit = Number(Field(obj, "current_user.daily_credit_limit")) ?? 0;
                var zone = Field(obj, "timezone") as string;
                a.Zone = zone;
                long? reset = null;
                if ((zone == "Asia/Shanghai" || zone == "UTC") && DateTime.TryParseExact(
                    Field(obj, "current_date") as string, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                    reset = new DateTimeOffset(day.AddDays(1), TimeSpan.FromHours(zone == "UTC" ? 0 : 8)).ToUnixTimeSeconds();
                if (tokenLimit > 0)
                {
                    var used = Required(obj, "today_used_tokens");
                    a.Usage = $"已用 {used:N0} / {tokenLimit:N0}";
                    a.Meters.Add(new Meter { Name = "每日 Token", Value = Remaining(used, tokenLimit), ResetAt = reset });
                }
                if (creditLimit > 0) a.Meters.Add(new Meter { Name = "每日 Credit",
                    Value = Remaining(Required(obj, "today_credit"), creditLimit), ResetAt = reset });
                if (a.Meters.Count == 0) throw new InvalidDataException("没有可计算的额度上限");
                a.Select(null);
                foreach (var field in new[] { "allowed_models", "gemini_allowed_models" })
                {
                    if (field == "gemini_allowed_models" && !Object.Equals(Field(obj, "gemini_enabled"), true)) continue;
                    if (Field(obj, field) is System.Collections.IList list)
                        a.Models.AddRange(list.OfType<string>().Where(ValidModel));
                }
            }
            else if (Field(obj, "balance_infos.0.total_balance") != null)
            {
                var row = Rows(obj, "balance_infos").OrderByDescending(r => Number(Field(r, "total_balance"))).First();
                a.Value = Required(row, "total_balance");
                a.Unit = (string)Field(row, "currency") == "CNY" ? "¥" : "$";
            }
            else
            {
                var data = Field(obj, "data") as Map ?? obj;
                if (data == null || Object.Equals(Field(data, "unlimited_quota"), true)) throw new InvalidDataException();
                if (data.ContainsKey("total_credits"))
                {
                    a.Value = Required(data, "total_credits") - Required(data, "total_usage");
                    a.Unit = "$";
                }
                else if (data.ContainsKey("total_granted"))
                {
                    double cap = Required(data, "total_granted");
                    a.Value = Remaining(cap - Required(data, "total_available"), cap);
                }
                else if (data.ContainsKey("quota"))
                    a.Value = Remaining(Required(data, "quota.used"), Required(data, "quota.limit"));
                else
                {
                    var unit = Field(data, "currency") as string;
                    if (unit != "CNY" && unit != "USD") throw new InvalidDataException("无法识别余额币种");
                    a.Unit = unit == "CNY" ? "¥" : "$";
                    a.Value = Required(data, "balance");
                }
            }
            if (a.Unit != "%") a.Label = "账户余额";
            else if (a.Value < 0 || a.Value > 100) throw new InvalidDataException("未找到有效百分比");
            if (obj.ContainsKey("recent_logs") || obj.ContainsKey("daily_summaries") || obj.ContainsKey("today_used_tokens"))
                AddDays(a, obj, p);
            return a;
        }

        static void AddDay(Archive a, string day, long? tokens, long? requests, Money reported)
        {
            DateTime date;
            if (!DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
                || !tokens.HasValue || requests > Int32.MaxValue) return;
            if (a.Days.TryGetValue(day,out var prior) && prior.Tokens == tokens && prior.Requests == requests)
                reported = Money.Best(reported,prior.Reported);
            a.Days[day] = new DailyUsage { Tokens = tokens.Value, Requests = (int?)requests, Reported = reported };
        }

        static void AddDays(Archive a, Map obj, Profile profile)
        {
            string currency = Field(obj,"currency") as string ?? Field(obj,"cost_currency") as string ??
                (Field(obj,"bailian_daily_summaries") != null && Field(obj,"today_credit") != null ? "CNY" : null);
            foreach (var row in Rows(obj, "daily_summaries"))
                AddDay(a, Field(row, "date") as string, Count(row, "total_tokens"), Count(row, "request_count"), Money.Reported(row,currency));
            var today = Money.Reported(new Map { ["cost"] = Field(obj,"today_cost") },currency);
            AddDay(a, Field(obj, "current_date") as string, Count(obj, "today_used_tokens"), Count(obj, "today_requests"), today);
            var zone = Field(obj, "timezone") as string;
            a.Zone = zone;
            var latest = DateTimeOffset.MinValue;
            foreach (var row in Rows(obj, "recent_logs"))
            {
                var status = Count(row, "status_code");
                var usage = Field(row,"usage") as Map ?? row;
                var parts = TokenParts.Read(usage);
                var count = Field(row,"total_tokens") != null ? Count(row,"total_tokens") :
                    Field(usage,"total_tokens") != null ? Count(usage,"total_tokens") : parts?.Total();
                var model = Field(row, "model") as string;
                var id = Convert.ToString(Field(row, "id"), CultureInfo.InvariantCulture);
                DateTimeOffset stamp;
                if (!status.HasValue || status < 200 || status >= 300 ||
                    String.IsNullOrWhiteSpace(model) || model.Length > 120 || model.Any(Char.IsControl)
                    || model.StartsWith("sk-") || model.StartsWith("Bearer ")
                    || !DateTimeOffset.TryParse(Field(row, "timestamp") as string, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out stamp)) continue;
                if (zone == "Asia/Shanghai") stamp = stamp.ToOffset(TimeSpan.FromHours(8));
                if (zone == "UTC") stamp = stamp.ToUniversalTime();
                if (stamp > latest) { latest = stamp; a.Model = model; a.Activity = stamp.ToUnixTimeSeconds(); }
                var turn = Field(row,"turn_id") as string;
                if (!String.IsNullOrEmpty(turn) && Field(row,"turn_status") as string == "completed" &&
                    !Object.Equals(Field(row,"is_subagent"),true) && Field(row,"error") == null)
                {
                    var title = Antigravity.ShowNames ? Field(row,"conversation_title") as string : null;
                    a.CompletedTurns.Add(new TurnDone(Storage.Key(profile),model,title,stamp,
                        (Field(row,"conversation_id") as string ?? "") + "/" + turn));
                }
                if (String.IsNullOrEmpty(id) || !count.HasValue || count > 1000000000000L) continue;
                var date = stamp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (!a.Days.TryGetValue(date, out var day)) a.Days[date] = day = new DailyUsage { LoggedOnly=true };
                var bill = new UsageBill { Parts = parts, At = stamp.ToUnixTimeSeconds(),
                    Reported = Money.Best(Money.Reported(row,currency),Money.Reported(usage,currency)) };
                day.AddCall(Storage.Hash(id),new UsageCall { Model = model, Tokens = count.Value, Bill = bill });
            }
            foreach (var d in a.Days.Values.Where(day => day.LoggedOnly))
            {
                d.Tokens = d.Calls.Values.Sum(c => c.Tokens);
                d.Requests = d.Calls.Count;
            }
        }

        static Archive LocalCodex()
        {
            var root = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (String.IsNullOrEmpty(root)) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            var folder = new DirectoryInfo(Path.Combine(root, "sessions"));
            if (!folder.Exists) throw new InvalidDataException("打开 Codex 后再试");
            var files = folder.EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories)
                .OrderByDescending(f => f.LastWriteTimeUtc).Take(6);
            foreach (var file in files)
            {
                string text;
                using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    stream.Position = Math.Max(0, stream.Length - 524288);
                    using (var reader = new StreamReader(stream, Encoding.UTF8)) text = reader.ReadToEnd();
                }
                foreach (var line in text.Split('\n').Reverse().Where(s => s.Length < 65536 && s.Contains("\"token_count\"")))
                {
                    Map evt;
                    try { evt = Storage.Json().Deserialize<Map>(line); } catch (ArgumentException) { continue; }
                    if (Field(evt, "payload.type") as string != "token_count") continue;
                    DateTimeOffset at;
                    if (!DateTimeOffset.TryParse(Field(evt, "timestamp") as string, out at)) continue;
                    var best = new Archive { Updated = at.ToUnixTimeSeconds() };
                    foreach (var field in new[] { "primary", "secondary" })
                    {
                        var quota = Field(evt, "payload.rate_limits." + field);
                        var used = Number(Field(quota, "used_percent"));
                        var reset = Count(quota, "resets_at");
                        if (!used.HasValue || used < 0 || used > 100 || reset <= Now) continue;
                        var mins = Count(quota, "window_minutes");
                        best.Meters.Add(new Meter { Name = mins == 10080 ? "每周" : mins == 300 ? "5 小时" :
                            mins == 1440 ? "每天" : field == "primary" ? "主要额度" : "次要额度",
                            Value = 100 - used.Value, ResetAt = reset });
                    }
                    if (best.Meters.Count > 0)
                    {
                        best.Activity = best.Updated;
                        foreach (var ctx in text.Split('\n').Reverse().Where(s => s.Length < 65536 && s.Contains("\"turn_context\"")))
                        {
                            try
                            {
                                var model = Field(Storage.Json().Deserialize<Map>(ctx), "payload.model") as string;
                                if (ValidModel(model)) { best.Model = model; break; }
                            }
                            catch (ArgumentException) { }
                        }
                        best.Select(null);
                        return best;
                    }
                }
            }
            throw new InvalidDataException("等待 Codex 上报有效额度");
        }

        public static bool ValidModel(string model) => !String.IsNullOrWhiteSpace(model) && model.Length <= 120
            && !model.Any(Char.IsControl) && !model.StartsWith("sk-") && !model.StartsWith("Bearer ");
    }
}
