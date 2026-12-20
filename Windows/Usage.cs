using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace QuotaRings
{
    public class Profile
    {
        public string Name, Server, Route, Secret, Series, Field, Limit;
        public int Mode;
        public bool Local, ApiHeader;
        public string Provider, SwitchId, Period;

        public static Profile Builtin(string id)
        {
            string name = id == "codex" ? "ChatGPT · Codex" :
                id == "gemini" ? "Antigravity · Gemini" :
                id == "partner" ? "Antigravity · Claude / GPT" : "Claude Code · 订阅";
            return new Profile { Local = true, Provider = id, Name = name };
        }

        public string Icon()
        {
            if (Local) return Provider ?? "codex";
            var host = new Uri(Server).Host;
            if (host == "api.deepseek.com") return "deepseek";
            if (host == "openrouter.ai") return "openrouter";
            return "gateway";
        }

        public void SetKey(string key)
        {
            Series = Storage.Hash(Server + "\n" + key);
            Secret = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key),
                Encoding.UTF8.GetBytes(Server), DataProtectionScope.CurrentUser));
        }

        public string Key()
        {
            if (!String.IsNullOrEmpty(SwitchId)) return SwitchDb.Credential(this);
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(Secret),
                Encoding.UTF8.GetBytes(Server), DataProtectionScope.CurrentUser));
        }
    }

    public class UsageCall
    {
        public string Model;
        public long Tokens;
        public UsageBill Bill;
        public UsageCall Enriched(UsageCall old)
        {
            if (old?.Bill == null || old.Model != Model) return this;
            var merged = new UsageBill { Reported=Money.Best(Bill?.Reported,old.Bill.Reported),
                Parts=Bill?.Parts ?? (Tokens == old.Tokens ? old.Bill.Parts : null), At=Bill?.At ?? old.Bill.At };
            return new UsageCall { Model=Model, Tokens=Tokens, Bill=merged };
        }
    }

    public class DailyUsage
    {
        public bool Local;
        public bool Sessions;
        public bool LoggedOnly;
        public Money Reported;
        public long Tokens;
        public int? Requests;
        public Dictionary<string, UsageCall> Calls = new Dictionary<string, UsageCall>();

        public void AddCall(string hash, UsageCall call)
        {
            Calls.TryGetValue(hash,out var old);
            Calls[hash] = call.Enriched(old);
        }

        public IEnumerable<ModelCount> Models(RateBook book = null)
        {
            return Spend.Rows(Calls.Values,book);
        }

        public string Coverage()
        {
            if (LoggedOnly) return "仅有已记录请求 · 网关未提供全天汇总";
            if (Sessions) return "本机会话记录 · 按模型请求统计";
            if (Local) return "仅本机代理记录 · 输入和输出合计";
            if (Calls.Count == 0) return Requests == 0 && Tokens == 0 ? "当日没有调用" : "仅有当日汇总";
            if (Requests == Calls.Count && Tokens == Calls.Values.Sum(c => c.Tokens)) return "明细与当日总量一致";
            return "已归集 " + Calls.Count + (Requests.HasValue ? " / " + Requests : "") + " 次 · 部分明细";
        }
    }

    public class ModelCount
    {
        public string Name;
        public long Tokens;
        public int Count;
        public Spend Spend = new Spend();
    }

    public class PointSample
    {
        public long Time;
        public double Value;
        public string Period;
    }

    public class Meter
    {
        public string Name;
        public double Value;
        public long? ResetAt;
    }

    public class Archive
    {
        // Internal so the JSON archive never persists conversation names.
        internal readonly List<TurnDone> CompletedTurns = new List<TurnDone>();
        public Dictionary<string, DailyUsage> Days = new Dictionary<string, DailyUsage>();
        public List<PointSample> History = new List<PointSample>();
        public string Unit = "%";
        public string Label, Model, Reset;
        public long? ResetAt;
        public List<Meter> Meters = new List<Meter>();
        public List<string> Models = new List<string>();
        public long Activity;
        public string Usage, Zone;
        public double Value;
        public long Updated;

        public void Apply(Archive current)
        {
            foreach (var pair in current.Days)
            {
                DailyUsage previous;
                if (!Days.TryGetValue(pair.Key, out previous)) Days[pair.Key] = pair.Value;
                else
                {
                    if (!pair.Value.LoggedOnly)
                    {
                        previous.LoggedOnly = false;
                        previous.Reported = previous.Tokens == pair.Value.Tokens && previous.Requests == pair.Value.Requests ?
                            Money.Best(pair.Value.Reported,previous.Reported) : pair.Value.Reported;
                        previous.Tokens = pair.Value.Tokens;
                        previous.Requests = pair.Value.Requests;
                    }
                    if (previous.Local && !pair.Value.Local && pair.Value.Calls.Count > 0) previous.Calls.Clear();
                    if (previous.Calls.Count == 0) previous.Local = pair.Value.Local;
                    if (previous.Local == pair.Value.Local)
                        foreach (var call in pair.Value.Calls) previous.AddCall(call.Key,call.Value);
                    if (previous.LoggedOnly)
                    {
                        previous.Tokens = previous.Calls.Values.Sum(c => c.Tokens);
                        previous.Requests = previous.Calls.Count;
                    }
                }
            }
            if (current.Updated < Updated) return;
            Label = current.Label;
            Model = current.Model;
            Reset = current.Reset;
            ResetAt = current.ResetAt;
            Meters = current.Meters;
            Models = current.Models;
            Activity = current.Activity;
            Usage = current.Usage;
            Zone = current.Zone;
            Unit = current.Unit;
            Value = current.Value;
            Updated = current.Updated;
            if (Meters.Count == 0) Record(Label, Value);
            else foreach (var meter in Meters) Record(meter.Name, meter.Value);
        }

        void Record(string period, double value)
        {
            var last = History.LastOrDefault(p => p.Period == period);
            if (last == null || last.Value != value || Updated - last.Time >= 60)
                History.Add(new PointSample { Time = Updated, Value = value, Period = period });
        }

        public void Select(string period)
        {
            var valid = Meters.Where(m => !m.ResetAt.HasValue || m.ResetAt > Sources.Now).ToList();
            var meter = valid.FirstOrDefault(m => m.Name == period) ?? valid.OrderBy(m => m.Value).FirstOrDefault()
                ?? Meters.OrderBy(m => m.Value).FirstOrDefault();
            if (meter == null) return;
            Label = meter.Name;
            Value = meter.Value;
            ResetAt = meter.ResetAt;
            Reset = ResetAt.HasValue ? DateTimeOffset.FromUnixTimeSeconds(ResetAt.Value).LocalDateTime.ToString("MM-dd HH:mm") : null;
        }

        public bool GetDualMeters(out Meter fiveHour, out Meter weekly)
        {
            Meter m5 = null;
            Meter mW = null;
            if (Unit != "%" || Meters == null || Meters.Count < 2)
            {
                fiveHour = null;
                weekly = null;
                return false;
            }
            foreach (var m in Meters)
            {
                if (m == null || string.IsNullOrEmpty(m.Name)) continue;
                if (m5 == null && (m.Name.Contains("5") || m.Name.Contains("小时") || m.Name == "主要额度"))
                    m5 = m;
                else if (mW == null && (m.Name.Contains("周") || m.Name == "次要额度"))
                    mW = m;
            }
            if (m5 == null || mW == null)
            {
                var ordered = Meters.Where(m => m != null).ToList();
                if (ordered.Count >= 2)
                {
                    if (m5 == null) m5 = ordered.FirstOrDefault(m => m != mW);
                    if (mW == null) mW = ordered.FirstOrDefault(m => m != m5);
                }
            }
            fiveHour = m5;
            weekly = mW;
            return fiveHour != null && weekly != null;
        }

        public string Display()
        {
            if (Updated == 0) return "—";
            if (Unit != "%") return Unit + Value.ToString("0.00");
            if (Value > 99 && Value < 100) return ">99%";
            if (Value > 0 && Value < 1) return "<1%";
            return Value.ToString("0") + "%";
        }
    }

    static class Storage
    {
        public static string Folder = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "QuotaRings", "Data");

        public static string Hash(string value)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }

        public static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength = 128 * 1024 * 1024, RecursionLimit = 48 };
        }

        public static T Load<T>(string name, T fallback)
        {
            var path = Path.Combine(Folder, name + ".json");
            return File.Exists(path) ? Json().Deserialize<T>(File.ReadAllText(path)) : fallback;
        }

        public static void Save(string name, object value)
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, name + ".json");
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, Json().Serialize(value), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static string Key(Profile profile)
        {
            if (profile.Local) return profile.Provider ?? "codex";
            return Hash(profile.Series + "|" + profile.Mode + "|" + profile.Field + "|" + profile.Limit);
        }
    }
}
