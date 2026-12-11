using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string, object>;
using static QuotaRings.Sources;

namespace QuotaRings
{
    static class Antigravity
    {
        static readonly HttpClient Local = new HttpClient(new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false
        }) { Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = 8 * 1024 * 1024 };
        static readonly SemaphoreSlim Gate = new SemaphoreSlim(1);
        static Dictionary<string, Archive> cached;
        static Dictionary<string, string> names = new Dictionary<string, string>();
        static long fetched, labelsFetched;
        static int lastPid;

        static string Group(string name)
        {
            var text = (name ?? "").ToLowerInvariant();
            if (text.Contains("gemini") || text.Contains("orchestrator")) return "gemini";
            if (text.Contains("claude") || text.Contains("gpt") || text.Contains("3p-")) return "partner";
            return null;
        }

        static async Task<Map> Call(int port, string token, string method, object payload)
        {
            var uri = $"http://127.0.0.1:{port}/exa.language_server_pb.LanguageServerService/{method}";
            using (var req = new HttpRequestMessage(HttpMethod.Post, uri))
            {
                req.Headers.Add("x-codeium-csrf-token", token);
                req.Headers.Add("Connect-Protocol-Version", "1");
                req.Content = new StringContent(Storage.Json().Serialize(payload), Encoding.UTF8, "application/json");
                using (var response = await Local.SendAsync(req).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    return Storage.Json().Deserialize<Map>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                }
            }
        }

        internal static Dictionary<string, Archive> Decode(Map obj, Dictionary<string, string> labels)
        {
            var result = new Dictionary<string, Archive>();
            foreach (var group in Rows(Field(obj, "response") as Map ?? obj, "groups"))
            {
                var id = Group(Field(group, "displayName") as string) ?? Group(Field(group, "buckets.0.bucketId") as string);
                if (id == null) continue;
                var a = new Archive { Updated = Now };
                foreach (var row in Rows(group, "buckets"))
                {
                    var window = Field(row, "window") as string;
                    var rawReset = Field(row, "resetTime") as string;
                    var remaining = Number(Field(row, "remainingFraction"));
                    if (!remaining.HasValue && rawReset != null && !row.ContainsKey("remainingFraction")) remaining = 0;
                    if (window == null || !remaining.HasValue || remaining < 0 || remaining > 1) continue;
                    a.Meters.Add(new Meter {
                        Name = window == "5h" ? "5 小时" : window == "weekly" ? "每周" : window == "daily" ? "每天" : window,
                        Value = 100 * remaining.Value,
                        ResetAt = DateTimeOffset.TryParse(rawReset, out var stamp) ? stamp.ToUnixTimeSeconds() : (long?)null
                    });
                }
                if (a.Meters.Count == 0) continue;
                a.Models = labels.Values.Where(name => Group(name) == id).Distinct().OrderBy(name => name).ToList();
                a.Select(null);
                result[id] = a;
            }
            return result;
        }

        static async Task Activity(int port, string token, Dictionary<string, Archive> groups)
        {
            var all = await Call(port, token, "GetAllCascadeTrajectories", new { });
            var entries = Field(all, "trajectorySummaries") as Map;
            if (entries == null) return;
            var newest = entries.OrderByDescending(row => Field(row.Value, "lastUserInputTime") as string).FirstOrDefault();
            var count = Count(newest.Value, "stepCount") ?? 0;
            if (count == 0) return;
            var tail = await Call(port, token, "GetCascadeTrajectorySteps",
                new { cascadeId = newest.Key, stepOffset = Math.Max(0, count - 5) });
            foreach (var step in Rows(tail, "steps").Reverse())
            {
                var key = Field(step, "metadata.generatorModel") as string ?? Field(step, "metadata.modelUsage.model") as string;
                if (key == null || !names.TryGetValue(key, out var model)) continue;
                var id = Group(model);
                var time = Field(step, "metadata.createdAt") as string ?? Field(newest.Value, "lastModifiedTime") as string;
                if (id == null || !groups.TryGetValue(id, out var group) || !DateTimeOffset.TryParse(time, out var at)) continue;
                group.Model = model;
                group.Activity = at.ToUnixTimeSeconds();
                break;
            }
        }

        static async Task<Dictionary<string, Archive>> Discover()
        {
            var dir = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini", "antigravity", "daemon"));
            if (dir.Exists)
            foreach (var file in dir.EnumerateFiles("hub_*.json").OrderByDescending(f => f.LastWriteTimeUtc))
            {
                try
                {
                    if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length > 65536) continue;
                    var hub = Storage.Json().Deserialize<Map>(File.ReadAllText(file.FullName));
                    int pid = checked((int)(Count(hub, "pid") ?? 0));
                    int port = checked((int)(Count(hub, "httpPort") ?? 0));
                    var token = Field(hub, "csrfToken") as string;
                    if (pid < 1 || port < 1024 || port > 65535 || String.IsNullOrWhiteSpace(token)) continue;
                    using (var process = Process.GetProcessById(pid))
                    {
                        string path = process.MainModule.FileName;
                        if (!path.EndsWith(@"\antigravity\resources\bin\language_server.exe", StringComparison.OrdinalIgnoreCase)
                            && !path.EndsWith(@"\antigravity\resources\app\extensions\antigravity\bin\language_server_windows_x64.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    var response = await Call(port, token, "RetrieveUserQuotaSummary", new { });
                    if (lastPid != pid) { lastPid = pid; names.Clear(); labelsFetched = 0; }
                    if (Now - labelsFetched > 300)
                    {
                        try
                        {
                            var config = await Call(port, token, "GetCascadeModelConfigData", new { });
                            foreach (var item in Rows(config, "clientModelConfigs"))
                            {
                                var label = Field(item, "label") as string;
                                var key = Field(item, "modelOrAlias.model") as string ?? Field(item, "modelId") as string;
                                if (key != null && ValidModel(label)) names[key] = label;
                            }
                            labelsFetched = Now;
                        }
                        catch (Exception) { /* Model labels are optional on older Hubs. */ }
                    }
                    var groups = Decode(response, names);
                    if (groups.Count == 0) continue;
                    try { await Activity(port, token, groups); }
                    catch (Exception) { /* Quotas remain valid without recent model metadata. */ }
                    return groups;
                }
                catch (Exception) { /* Ignore stale descriptors left by a stopped Hub. */ }
            }
            throw new InvalidDataException("请打开 Antigravity 并登录");
        }

        public static async Task<Archive> Read(string id)
        {
            await Gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (cached == null || Now - fetched >= 3)
                {
                    cached = await Discover().ConfigureAwait(false);
                    fetched = Now;
                }
                if (!cached.ContainsKey(id)) throw new InvalidDataException("账户未返回此额度组");
                return cached[id];
            }
            finally { Gate.Release(); }
        }
    }
}
