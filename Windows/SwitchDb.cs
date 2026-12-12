using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QuotaRings
{
    // Use the system SQLite runtime. No migrations, settings changes or provider switching.
    static class SwitchDb
    {
        internal static string FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".cc-switch", "cc-switch.db");

        const string Library = "winsqlite3.dll";
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_close(IntPtr db);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int length, out IntPtr stmt, IntPtr tail);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int sqlite3_bind_text16(IntPtr stmt, int index, string value, int length, IntPtr destructor);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr sqlite3_column_text16(IntPtr stmt, int index);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_finalize(IntPtr stmt);

        static IEnumerable<string[]> Query(string sql, params string[] args) => QueryFile(FileName, sql, args);

        internal static IEnumerable<string[]> QueryFile(string file, string sql, params string[] args)
        {
            if (!File.Exists(file)) yield break;
            var db = IntPtr.Zero;
            var stmt = IntPtr.Zero;
            try
            {
                if (sqlite3_open_v2(Encoding.UTF8.GetBytes(file + "\0"), out db, 1, IntPtr.Zero) != 0) yield break;
                if (sqlite3_prepare16_v2(db, sql, -1, out stmt, IntPtr.Zero) != 0) yield break;
                for (int i = 0; i < args.Length; i++)
                    if (sqlite3_bind_text16(stmt, i + 1, args[i], -1, new IntPtr(-1)) != 0) yield break;
                while (sqlite3_step(stmt) == 100)
                {
                    var values = new string[sqlite3_column_count(stmt)];
                    for (int i = 0; i < values.Length; i++)
                        values[i] = Marshal.PtrToStringUni(sqlite3_column_text16(stmt, i)) ?? "";
                    yield return values;
                }
            }
            finally
            {
                if (stmt != IntPtr.Zero) sqlite3_finalize(stmt);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
        }

        public sealed class Choice
        {
            public string Id, Server;
            public override string ToString() => "CC Switch · " + new Uri(Server).Host;
        }

        static readonly Regex BaseUrl = new Regex(@"(?m)^\s*base_url\s*=\s*[""']([^""']+)[""']\s*(?:#[^\r\n]*)?$");
        static string Address(Map settings)
        {
            var matches = BaseUrl.Matches(Sources.Field(settings, "config") as string ?? "");
            if (matches.Count != 1) return null;
            try { return Sources.Normalize(matches[0].Groups[1].Value); }
            catch (InvalidDataException) { return null; }
        }

        public static List<Choice> Choices()
        {
            var choices = new List<Choice>();
            try
            {
                foreach (var row in Query("SELECT id,settings_config FROM providers WHERE app_type='codex' ORDER BY id"))
                {
                    try
                    {
                        var server = Address(Storage.Json().Deserialize<Map>(row[1]));
                        if (server != null) choices.Add(new Choice { Id = row[0], Server = server });
                    }
                    catch (ArgumentException) { }
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return choices;
        }

        public static string Credential(Profile profile)
        {
            var row = Query("SELECT settings_config FROM providers WHERE app_type='codex' AND id=? LIMIT 1", profile.SwitchId).FirstOrDefault();
            if (row == null) throw new InvalidDataException("CC Switch 中没有此配置");
            var config = Storage.Json().Deserialize<Map>(row[0]);
            if (Address(config) != profile.Server) throw new InvalidDataException("CC Switch 地址已变更，请重新选择");
            var key = Sources.Field(config, "auth.OPENAI_API_KEY") as string;
            if (String.IsNullOrWhiteSpace(key)) throw new InvalidDataException("此配置没有可用密钥");
            return key;
        }

        public static string[] Recent()
        {
            try
            {
                return Query(@"SELECT provider_id, model, created_at FROM proxy_request_logs
                    WHERE app_type='codex' AND data_source='proxy' AND status_code BETWEEN 200 AND 299
                    ORDER BY created_at DESC LIMIT 1").FirstOrDefault();
            }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
        }

        public static void Supplement(Profile profile, Archive data)
        {
            var missing = new HashSet<string>(data.Days.Where(p => p.Value.Tokens > 0 && p.Value.Calls.Count == 0)
                .Select(p => p.Key));
            if (missing.Count == 0) return;
            var first = DateTime.ParseExact(missing.Min(), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var after = new DateTimeOffset(first, TimeSpan.FromHours(14)).ToUnixTimeSeconds();
            var columns = new HashSet<string>(Query("PRAGMA table_info(proxy_request_logs)").Select(r => r[1]));
            var extra = String.Join(",",new[] { "cache_read_tokens","cache_creation_tokens","input_token_semantics","total_cost_usd" }
                .Select(c => columns.Contains(c) ? c : "0"));
            var sql = "SELECT request_id,created_at,model,input_tokens+output_tokens,input_tokens,output_tokens," + extra + @" FROM proxy_request_logs
                WHERE provider_id=? AND app_type='codex' AND data_source='proxy' AND created_at>=CAST(? AS INTEGER)
                AND status_code BETWEEN 200 AND 299 AND input_tokens>=0 AND output_tokens>=0";
            foreach (var row in Query(sql, profile.SwitchId, after.ToString(CultureInfo.InvariantCulture)))
            {
                if (row[0] == "" || !long.TryParse(row[1], out var stamp) || !Sources.ValidModel(row[2])
                    || stamp < 0 || stamp > 253402214399 || !long.TryParse(row[3], out var tokens)) continue;
                var time = DateTimeOffset.FromUnixTimeSeconds(stamp);
                if (data.Zone == "Asia/Shanghai") time = time.ToOffset(TimeSpan.FromHours(8));
                else if (data.Zone != "UTC") time = time.ToLocalTime();
                var date = time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (!missing.Contains(date)) continue;
                var day = data.Days[date];
                day.Local = true;
                var part = TokenParts.Read(new Map { ["input_tokens"]=row[4], ["output_tokens"]=row[5],
                    ["cached_tokens"]=row[6], ["cache_creation_tokens"]=row[7] },row[8] != "2");
                var cost = Sources.Number(row[9]);
                var quote = cost > 0 && cost < 1e12 ? new Money { Currency="USD", Origin=Money.Proxy, Value=cost.Value } : null;
                day.Calls[Storage.Hash(row[0])] = new UsageCall { Model = row[2], Tokens = part?.Total() ?? tokens,
                    Bill = new UsageBill { Parts=part, Reported=quote, At=stamp } };
            }
        }
    }
}
