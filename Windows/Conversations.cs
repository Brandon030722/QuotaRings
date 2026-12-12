using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Map = System.Collections.Generic.Dictionary<string,object>;
using static QuotaRings.Sources;

namespace QuotaRings
{
    enum BubbleMode { Title, Model, Off }

    // This object never goes to Storage. Completion IDs are hashed before deduplication.
    sealed class TurnDone
    {
        public readonly string Source, Model, Name, Key;
        public readonly DateTimeOffset At;
        public TurnDone(string source, string model, string title, DateTimeOffset at, string id)
        {
            Source = source; Model = model; Name = ShortName(title); At = at;
            Key = Storage.Hash(source + "/" + id);
        }
        public static string ShortName(string title, int limit = 15)
        {
            title = title?.Trim();
            if (String.IsNullOrEmpty(title) || Encoding.UTF8.GetByteCount(title) > 8192 || title.Any(Char.IsControl) ||
                Regex.IsMatch(title, @"(?i)://|(?:sk|ghp|gho|github_pat)[-_]|bearer\s|/Users/|\\Users\\|[a-z0-9+/=]{30,}|[\u2028-\u202E\u2066-\u2069]"))
                return null;
            var chars = StringInfo.ParseCombiningCharacters(title);
            if (chars.Length <= limit) return title;
            int end = chars[limit-1];
            while (end > 0 && (title[end-1] == '\u200D' || title[end] == '\u200D'))
            {
                end--;
                if (end > 0 && Char.IsLowSurrogate(title[end])) end--;
            }
            return end > 0 ? title.Substring(0,end).TrimEnd() + "…" : null;
        }
        public string Subject(BubbleMode mode) => mode == BubbleMode.Title && Name != null ?
            "「" + Name + "」" : (ShortName(Model,32) ?? "当前模型") + " ";
        public const string Completed = "任务跑完";
        public string Text(BubbleMode mode) => Subject(mode) + Completed;
    }

    sealed class CompletionFilter
    {
        readonly DateTimeOffset launched;
        readonly Dictionary<string,DateTimeOffset> seen = new Dictionary<string,DateTimeOffset>();
        public CompletionFilter(DateTimeOffset? at = null) { launched = at ?? DateTimeOffset.Now; }
        public IEnumerable<TurnDone> Take(IEnumerable<TurnDone> list, DateTimeOffset? at = null)
        {
            var now = at ?? DateTimeOffset.Now;
            foreach (var item in seen.Where(e => (now-e.Value).TotalSeconds > 180).ToList()) seen.Remove(item.Key);
            foreach (var e in list.OrderBy(i => i.At))
            {
                if (e.At < launched || (now-e.At).TotalSeconds > 90 || e.At > now.AddSeconds(5) || seen.ContainsKey(e.Key)) continue;
                seen.Add(e.Key,now);
                yield return e;
            }
        }
    }

    sealed class ConversationChanges
    {
        internal sealed class Sample
        {
            internal string Day, Key;
            internal UsageCall Call;
        }
        public readonly Dictionary<string,List<Sample>> Usage = new Dictionary<string,List<Sample>>();
        public readonly List<TurnDone> Finished = new List<TurnDone>();

        public void Record(string source, string model, DateTimeOffset at, string key, TokenParts parts, Money amount = null)
        {
            if (!parts.Valid() || (parts.Total() == 0 && amount == null)) return;
            if (!Usage.TryGetValue(source,out var calls)) Usage[source] = calls = new List<Sample>();
            calls.Add(new Sample { Day=at.ToLocalTime().ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
                Key=Storage.Hash(key), Call=new UsageCall { Model=model, Tokens=parts.Total(),
                    Bill=new UsageBill { Parts=parts, Reported=amount, At=at.ToUnixTimeSeconds() } } });
        }

        public static bool Apply(Archive archive, IEnumerable<Sample> list)
        {
            bool changed = false;
            foreach (var sample in list)
            {
                if (!archive.Days.TryGetValue(sample.Day,out var day))
                    archive.Days[sample.Day] = day = new DailyUsage { Sessions=true };
                if (day.Calls.TryGetValue(sample.Key, out var prior))
                {
                    sample.Call = sample.Call.Enriched(prior);
                    if (prior.Model == sample.Call.Model && prior.Tokens == sample.Call.Tokens &&
                        prior.Bill?.Parts?.Key() == sample.Call.Bill?.Parts?.Key() &&
                        prior.Bill?.Reported?.Value == sample.Call.Bill?.Reported?.Value &&
                        prior.Bill?.Reported?.Origin == sample.Call.Bill?.Reported?.Origin &&
                        prior.Bill?.Reported?.Currency == sample.Call.Bill?.Reported?.Currency) continue;
                    day.Tokens -= prior.Tokens;
                }
                day.Calls[sample.Key] = sample.Call;
                day.Tokens += sample.Call.Tokens;
                day.Requests = day.Calls.Count;
                changed = true;
            }
            return changed;
        }

        public static bool Root(Map summary) =>
            (Count(summary,"trajectoryMetadata.nestingDepth") ?? 0) == 0 &&
            Field(summary,"trajectoryMetadata.parentConversationId") == null &&
            Field(summary,"trajectoryMetadata.subagentSpec") == null;

        public void Hub(string id, Map summary, List<Map> steps, Dictionary<string,string> names, bool showNames,
                        Dictionary<string,Archive> groups)
        {
            if (!Root(summary)) return;
            string source = null, model = null;
            foreach (var step in steps)
            {
                var info = Field(step,"metadata.modelUsage") as Map;
                var key = Field(step,"metadata.generatorModel") as string ?? Field(info,"model") as string;
                if (key == null) continue;
                if (!names.TryGetValue(key,out var label)) label = Field(info,"model") as string ?? key;
                var provider = Antigravity.Group(label);
                string time = Field(step,"metadata.completedAt") as string ?? Field(step,"metadata.createdAt") as string
                    ?? Field(summary,"lastModifiedTime") as string;
                if (provider == null || !ValidModel(label) || !DateTimeOffset.TryParse(time,out var at)) continue;
                source = provider; model = label;
                if (groups.TryGetValue(source,out var group) && group.Activity < at.ToUnixTimeSeconds())
                {
                    group.Model = label;
                    group.Activity = at.ToUnixTimeSeconds();
                }
                var parts = TokenParts.Read(info,false);
                var reference = Field(info,"messageId") as string ?? Field(info,"responseId") as string ??
                    Field(step,"metadata.modelApiContentId") as string ?? Field(step,"metadata.createdAt") as string;
                if (parts != null && !String.IsNullOrEmpty(reference) && Field(step,"status") as string == "CORTEX_STEP_STATUS_DONE")
                    Record(source,model,at,id + "/" + reference,parts);
            }
            var last = steps.LastOrDefault();
            var end = Field(last,"metadata.completedAt") as string ?? Field(summary,"lastModifiedTime") as string;
            var execution = Field(last,"metadata.executionId") as string ?? Field(last,"metadata.completedAt") as string;
            if (source != null && !Object.Equals(Field(summary,"killed"),true) &&
                Field(summary,"status") as string == "CASCADE_RUN_STATUS_IDLE" &&
                Field(summary,"latestExecutorTerminationReason") as string == "EXECUTOR_TERMINATION_REASON_NO_TOOL_CALL" &&
                Field(last,"type") as string == "CORTEX_STEP_TYPE_PLANNER_RESPONSE" &&
                Field(last,"status") as string == "CORTEX_STEP_STATUS_DONE" &&
                !String.IsNullOrEmpty(execution) && DateTimeOffset.TryParse(end,out var stamp))
                Finished.Add(new TurnDone(source,model,showNames ? Field(summary,"summary") as string : null,stamp,id + "/" + execution));
        }
    }

    sealed class ConversationCursor
    {
        public long Offset;
        bool skipping, nested;
        long titleOffset;
        int titleLength;
        string model, turn, aborted, claudeTitle, claudeId, claudeModel;
        TokenParts previous, claudeUsage;

        internal void Codex(Map item, string session, string title, string fallback, ConversationChanges result)
        {
            var payload = Field(item,"payload") as Map;
            if (payload == null) return;
            var type = Field(item,"type") as string;
            if (type == "session_meta")
            {
                nested = Field(payload,"source.subagent") != null || Field(payload,"source") as string == "subagent" ||
                    Field(payload,"source") as string == "guardian";
                return;
            }
            if (nested) return;
            var modelId = Field(payload,"model") as string;
            var turnId = Field(payload,"turn_id") as string;
            if (type == "turn_context")
            {
                if (ValidModel(modelId)) model = modelId;
                turn = turnId ?? turn;
                return;
            }
            var raw = Field(item,"timestamp") as string;
            if (type != "event_msg" || !DateTimeOffset.TryParse(raw,out var stamp)) return;
            var id = turnId ?? turn ?? raw;
            var name = model ?? fallback;
            switch (Field(payload,"type") as string)
            {
                case "task_started": case "turn_started":
                    turn = id;
                    model = ValidModel(modelId) ? modelId : fallback;
                    aborted = null;
                    break;
                case "turn_aborted": case "task_aborted": case "turn_failed": case "task_failed":
                    aborted = id;
                    break;
                case "task_complete": case "turn_completed":
                    if (id == aborted || Field(payload,"error") != null ||
                        !new[] {"completed","success","succeeded"}.Contains(Field(payload,"status") as string ?? "completed")) return;
                    result.Finished.Add(new TurnDone("codex",name,title,stamp,session + "/" + id));
                    break;
                case "token_count":
                    var info = Field(payload,"info") as Map;
                    var current = TokenParts.Read(Field(info,"total_token_usage") as Map);
                    var delta = TokenParts.Read(Field(info,"last_token_usage") as Map);
                    if (current != null)
                    {
                        if (previous == null) delta = delta ?? current;
                        else
                        {
                            var change = current.Minus(previous);
                            if (change.Valid()) delta = change;
                        }
                        previous = current;
                    }
                    if (delta == null || delta.Total() == 0) return;
                    result.Record("codex",name,stamp,session + "/" + (current?.Key() ?? raw + "/" + delta.Key()),delta,Money.Reported(info));
                    break;
            }
        }

        internal void Claude(Map item, string session, bool showNames, ConversationChanges result)
        {
            if (Object.Equals(Field(item,"isSidechain"),true)) return;
            var type = Field(item,"type") as string;
            if (type == "custom-title" || type == "ai-title")
            {
                claudeTitle = showNames ? TurnDone.ShortName(Field(item,"customTitle") as string ?? Field(item,"aiTitle") as string) : null;
                return;
            }
            var message = Field(item,"message") as Map;
            var id = Field(message,"id") as string;
            if (type != "assistant" || Object.Equals(Field(item,"isApiErrorMessage"),true) || String.IsNullOrEmpty(id)
                || !DateTimeOffset.TryParse(Field(item,"timestamp") as string,out var at)) return;
            var name = Field(message,"model") as string ?? (claudeId == id ? claudeModel : null);
            if (!ValidModel(name) || name == "<synthetic>") return;
            var parts = TokenParts.Read(Field(message,"usage") as Map,false);
            if (parts != null) { claudeUsage = parts; claudeId = id; claudeModel = name; }
            var reason = Field(message,"stop_reason") as string;
            if (reason == null) return;
            if (id == claudeId && claudeUsage != null)
            {
                result.Record("claude",name,at,session + "/" + id,claudeUsage,Money.Reported(item));
                claudeUsage = null;
            }
            if (reason == "end_turn" || reason == "stop_sequence")
                result.Finished.Add(new TurnDone("claude",name,showNames ? claudeTitle : null,at,session + "/" + id));
        }

        internal void Read(FileInfo file, string fallback, string title, bool showNames, ConversationChanges result)
        {
            if (!showNames) claudeTitle = null;
            if (file.Length <= Offset) return;
            var session = Path.GetFileNameWithoutExtension(file.Name);
            using (var input = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                const int block = 2*1024*1024;
                long stop = Math.Min(input.Length,Offset + 64L*1024*1024);
                var buffer = new byte[Math.Min(block,input.Length-Offset)];
                var json = Storage.Json();
                if (showNames && claudeTitle == null && titleLength > 0)
                {
                    input.Position = titleOffset;
                    var data = new byte[titleLength];
                    if (input.Read(data,0,data.Length) == data.Length)
                    {
                        try
                        {
                            var entry = json.Deserialize<Map>(Encoding.UTF8.GetString(data));
                            var type = Field(entry,"type") as string;
                            if (type == "custom-title" || type == "ai-title")
                                claudeTitle = TurnDone.ShortName(Field(entry,"customTitle") as string ?? Field(entry,"aiTitle") as string);
                        }
                        catch (ArgumentException) { }
                        catch (InvalidOperationException) { }
                    }
                }
                while (Offset < stop)
                {
                    input.Position = Offset;
                    int n = input.Read(buffer,0,buffer.Length), p = 0;
                    while (p < n)
                    {
                        int lf = Array.IndexOf(buffer,(byte)10,p,n-p);
                        if (lf < 0) break;
                        int start = p;
                        p = lf+1;
                        if (skipping) { skipping = false; continue; }
                        int len = lf-start;
                        if (fallback != null)
                        {
                            string prefix = Encoding.UTF8.GetString(buffer,start,Math.Min(320,len));
                            if (!prefix.Contains("\"event_msg\"") && !prefix.Contains("\"turn_context\"") &&
                                !prefix.Contains("\"session_meta\"")) continue;
                            if (prefix.Contains("\"event_msg\"") && !prefix.Contains("\"token_count\"") &&
                                !prefix.Contains("\"turn_") && !prefix.Contains("\"task_")) continue;
                        }
                        try
                        {
                            var item = json.Deserialize<Map>(Encoding.UTF8.GetString(buffer,start,len));
                            if (fallback != null) Codex(item,session,showNames ? title : null,fallback,result);
                            else
                            {
                                var type = Field(item,"type") as string;
                                if ((type == "custom-title" || type == "ai-title") && !Object.Equals(Field(item,"isSidechain"),true))
                                { titleOffset = Offset + start; titleLength = len; }
                                Claude(item,session,showNames,result);
                            }
                        }
                        catch (ArgumentException) { }
                        catch (InvalidOperationException) { }
                    }
                    if (p == 0)
                    {
                        if (n < block) return;
                        skipping = true;
                        p = n;
                    }
                    Offset += p;
                }
            }
        }
    }

    sealed class ConversationScanner
    {
        readonly string root, projects;
        readonly Dictionary<string,ConversationCursor> cursors = new Dictionary<string,ConversationCursor>(StringComparer.OrdinalIgnoreCase);
        DateTimeOffset lastList = DateTimeOffset.MinValue;
        readonly List<string> claude = new List<string>(), rollouts = new List<string>();

        public ConversationScanner(string codexHome = null, string claudeHome = null)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            root = codexHome ?? Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(home,".codex");
            projects = Path.Combine(claudeHome ?? Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Path.Combine(home,".claude"),"projects");
        }

        static bool Plain(DirectoryInfo dir) => dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) == 0;
        static void Collect(DirectoryInfo dir, string pattern, int depth, DateTime since, List<string> result)
        {
            if (!Plain(dir)) return;
            foreach (var file in dir.EnumerateFiles(pattern))
                if (file.LastWriteTimeUtc >= since && (file.Attributes & FileAttributes.ReparsePoint) == 0) result.Add(file.FullName);
            if (depth > 0) foreach (var child in dir.EnumerateDirectories()) Collect(child,pattern,depth-1,since,result);
        }
        void Visit(FileInfo file, string folder, string model, string title, bool showNames, ConversationChanges result, DateTime since)
        {
            if (!file.FullName.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
                || file.Extension != ".jsonl" || !file.Exists || file.LastWriteTimeUtc < since ||
                (file.Attributes & FileAttributes.ReparsePoint) != 0) return;
            for (var p = file.Directory; p != null && p.FullName.Length >= folder.Length; p = p.Parent) if (!Plain(p)) return;
            if (!cursors.TryGetValue(file.FullName,out var cursor) || file.Length < cursor.Offset)
                cursors[file.FullName] = cursor = new ConversationCursor();
            cursor.Read(file,model,title,showNames,result);
        }

        public ConversationChanges Scan(bool showNames, DateTimeOffset? clock = null)
        {
            var result = new ConversationChanges();
            var now = clock ?? DateTimeOffset.Now;
            var since = now.AddDays(-30);
            var sessions = Path.Combine(root,"sessions");
            string database = Directory.Exists(root) ? Directory.EnumerateFiles(root,"state_*.sqlite")
                .Where(f => Regex.IsMatch(Path.GetFileName(f),@"^state_\d+\.sqlite$"))
                .OrderByDescending(f => f.Length).ThenByDescending(f => f).FirstOrDefault() : null;
            if ((now-lastList).TotalSeconds >= 5)
            {
                claude.Clear();
                rollouts.Clear();
                if (Directory.Exists(projects))
                    foreach (var dir in new DirectoryInfo(projects).EnumerateDirectories()) Collect(dir,"*.jsonl",0,since.UtcDateTime,claude);
                if (database == null) Collect(new DirectoryInfo(sessions),"rollout-*.jsonl",3,since.UtcDateTime,rollouts);
                lastList = now;
            }
            if (database != null)
            {
                var columns = new HashSet<string>(SwitchDb.QueryFile(database,"PRAGMA table_info(threads)").Select(r => r[1]));
                var title = showNames && columns.Contains("title") ?
                    (columns.Contains("name") ? "substr(COALESCE(NULLIF(name,''),title),1,181)" : "substr(title,1,181)") : "''";
                var sql = "SELECT rollout_path,model," + title + @" FROM threads WHERE archived=0 AND updated_at >= CAST(? AS INTEGER)
                    AND model IS NOT NULL AND model != 'codex-auto-review' AND source NOT LIKE '%subagent%'
                    AND source NOT LIKE '%guardian%' ORDER BY updated_at DESC LIMIT 128";
                foreach (var r in SwitchDb.QueryFile(database,sql,since.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)))
                {
                    if (!ValidModel(r[1])) continue;
                    string path = r[0].StartsWith(@"\\?\") ? r[0].Substring(4) : r[0];
                    try { Visit(new FileInfo(path),sessions,r[1],r[2],showNames,result,since.UtcDateTime); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            else foreach (var path in rollouts) Visit(new FileInfo(path),sessions,"Codex",null,showNames,result,since.UtcDateTime);
            foreach (var path in claude) Visit(new FileInfo(path),projects,null,null,showNames,result,since.UtcDateTime);
            foreach (var list in result.Usage.Values) list.RemoveAll(v => v.Call.Bill.At < since.ToUnixTimeSeconds());
            result.Finished.RemoveAll(e => (now-e.At).TotalSeconds > 90);
            return result;
        }
    }
}
