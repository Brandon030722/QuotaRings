using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Map = System.Collections.Generic.Dictionary<string, object>;
using static QuotaRings.Sources;

namespace QuotaRings
{
    static class ClaudeStatus
    {
        static readonly string Config = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        static string Settings => Path.Combine(Config, "settings.json");
        static string Snapshot => Path.Combine(Storage.Folder, "claude-status.json");
        static string Command => "\"" + Assembly.GetExecutingAssembly().Location.Replace('\\', '/') + "\" --claude-status";

        public static bool Connected()
        {
            try
            {
                return File.Exists(Settings) && Field(Storage.Json().Deserialize<Map>(File.ReadAllText(Settings)),
                    "statusLine.command") as string == Command;
            }
            catch (Exception) { return false; }
        }

        public static void Configure(bool enable)
        {
            ConfigureFile(Settings, enable);
            if (!enable && File.Exists(Snapshot)) File.Delete(Snapshot);
        }

        internal static void ConfigureFile(string path, bool enable)
        {
            var existed = File.Exists(path);
            if (existed && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("请在 Claude Code 中手动配置状态栏");
            var before = existed ? File.ReadAllBytes(path) : Encoding.UTF8.GetBytes("{}");
            var obj = Storage.Json().Deserialize<Map>(Encoding.UTF8.GetString(before).TrimStart('\uFEFF'));
            if (obj == null) throw new InvalidDataException("无法读取 Claude Code 设置");
            if (obj.ContainsKey("statusLine") && Field(obj, "statusLine.command") as string != Command)
                throw new InvalidDataException("已保留现有状态栏。请先在 Claude Code 中选择空闲的状态栏。");
            if (enable) obj["statusLine"] = new { type = "command", command = Command };
            else if (!obj.Remove("statusLine")) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, Storage.Json().Serialize(obj), new UTF8Encoding(false));
                if (existed)
                {
                    if (!before.SequenceEqual(File.ReadAllBytes(path))) throw new IOException("设置已变更");
                    File.Replace(temp, path, null);
                }
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static Archive Parse(Map input)
        {
            var model = Field(input, "model.display_name") as string ?? Field(input, "model.id") as string;
            var data = new Archive { Updated = Now, Activity = Now, Model = ValidModel(model) ? model : null };
            foreach (var key in new[] { "five_hour", "seven_day", "spend_limit" })
            {
                var node = Field(input, "rate_limits." + key);
                var used = Number(Field(node, "used_percentage"));
                if (!used.HasValue || used < 0 || used > 100) continue;
                data.Meters.Add(new Meter { Name = key == "five_hour" ? "5 小时" : key == "seven_day" ? "每周" : "费用限额",
                    Value = 100 - used.Value, ResetAt = Count(node, "resets_at") });
            }
            data.Select(null);
            return data;
        }

        public static int Receive()
        {
            try
            {
                using (var reader = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8))
                using (var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)))
                {
                    var data = Parse(Storage.Json().Deserialize<Map>(reader.ReadToEnd()));
                    Storage.Save("claude-status", data);
                    output.WriteLine(String.Join(" · ", new[] { data.Model ?? "Claude Code" }
                        .Concat(data.Meters.Select(m => $"{m.Name} 剩余 {m.Value:0}%"))));
                }
                return 0;
            }
            catch (Exception) { return 1; }
        }

        public static Archive Load()
        {
            var data = Storage.Load<Archive>("claude-status", null);
            if (data == null) throw new InvalidDataException(Connected() ? "等待 Claude Code 会话上报" : "请连接 Claude Code 状态栏");
            if (data.Meters.Count == 0) throw new InvalidDataException("本次会话未上报订阅额度");
            if (data.Meters.All(m => m.ResetAt <= Now)) throw new InvalidDataException("等待 Claude Code 更新周期");
            data.Select(null);
            return data;
        }
    }
}
