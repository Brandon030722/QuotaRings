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

        public void SetKey(string key)
        {
            Series = Storage.Hash(Server + "\n" + key);
            Secret = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key),
                Encoding.UTF8.GetBytes(Server), DataProtectionScope.CurrentUser));
        }

        public string Key()
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(Secret),
                Encoding.UTF8.GetBytes(Server), DataProtectionScope.CurrentUser));
        }
    }

    public class UsageCall
    {
        public string Model;
        public long Tokens;
    }

    public class DailyUsage
    {
        public long Tokens;
        public int? Requests;
        public Dictionary<string, UsageCall> Calls = new Dictionary<string, UsageCall>();

        public IEnumerable<ModelCount> Models()
        {
            return Calls.Values.GroupBy(c => c.Model)
                .Select(g => new ModelCount { Name = g.Key, Tokens = g.Sum(c => c.Tokens), Count = g.Count() })
                .OrderByDescending(m => m.Tokens).ThenBy(m => m.Name);
        }

        public string Coverage()
        {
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
    }

    public class PointSample
    {
        public long Time;
        public double Value;
    }

    public class Archive
    {
        public Dictionary<string, DailyUsage> Days = new Dictionary<string, DailyUsage>();
        public List<PointSample> History = new List<PointSample>();
        public string Unit = "%";
        public string Label, Model, Reset;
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
                    previous.Tokens = pair.Value.Tokens;
                    previous.Requests = pair.Value.Requests;
                    foreach (var call in pair.Value.Calls) previous.Calls[call.Key] = call.Value;
                }
            }
            if (current.Updated < Updated) return;
            Label = current.Label;
            Model = current.Model;
            Reset = current.Reset;
            Unit = current.Unit;
            Value = current.Value;
            Updated = current.Updated;
            var last = History.LastOrDefault();
            if (last == null || last.Value != Value || Updated - last.Time >= 60)
                History.Add(new PointSample { Time = Updated, Value = Value });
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
            if (profile.Local) return "codex";
            return Hash(profile.Series + "|" + profile.Mode + "|" + profile.Field + "|" + profile.Limit);
        }
    }
}
