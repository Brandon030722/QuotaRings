using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Map = System.Collections.Generic.Dictionary<string, object>;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyTitle("Quota Rings")]
[assembly: AssemblyProduct("Quota Rings")]
[assembly: AssemblyVersion("1.6.8.0")]
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace QuotaRings
{
    static class Program
    {
        internal static readonly string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "QuotaRings", "QuotaRings.exe");
        static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Quota Rings.lnk");

        [STAThread]
        public static int Main(string[] args)
        {
            bool test = args.Length == 2 && args[0] == "--verify";
            if (args.Length == 1 && args[0] == "--claude-status") return ClaudeStatus.Receive();
            try
            {
                if (test) return Verify(args[1]);
                if (args.Length == 3 && args[0] == "--apply-update") return UpdateInstaller.Apply(args[1],args[2]);
                using (var mutex = new Mutex(false, @"Local\QuotaRings.Widget"))
                {
                    bool acquired;
                    try { acquired = mutex.WaitOne(0); } catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired)
                    {
                        MessageBox.Show("Quota Rings 正在运行。升级前请右键圆环退出。");
                        return 0;
                    }
                    if (!String.Equals(Assembly.GetExecutingAssembly().Location, Target, StringComparison.OrdinalIgnoreCase))
                    {
                        Install();
                        mutex.ReleaseMutex();
                        Process.Start(Target);
                        return 0;
                    }
                    try {
                        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                        bool updated = args.Length == 2 && args[0] == "--updated";
                        var widget = new Widget(false, updated);
                        app.MainWindow = widget;
                        if (updated) widget.ContentRendered += delegate { UpdateInstaller.Confirm(args[1]); };
                        return app.Run(widget);
                    }
                    finally { mutex.ReleaseMutex(); }
                }
            }
            catch (Exception ex)
            {
                if (test) File.WriteAllText(args[1] + ".error", ex.ToString());
                else MessageBox.Show("无法启动 Quota Rings。请确认已关闭旧版，并检查本地存储权限。");
                return 1;
            }
        }

        static void Install()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Target));
            Directory.CreateDirectory(Path.GetDirectoryName(Shortcut));
            if (File.Exists(Target) && FileVersionInfo.GetVersionInfo(Target).ProductName != "Quota Rings")
                throw new IOException("Target is occupied");
            string temp = Target + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.Copy(Assembly.GetExecutingAssembly().Location, temp);
                if (File.Exists(Target)) File.Replace(temp, Target, null);
                else File.Move(temp, Target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            SaveShortcut(Shortcut);
        }

        static dynamic OpenShortcut(string path)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            return shell.CreateShortcut(path);
        }

        static void SaveShortcut(string path)
        {
            dynamic shortcut = OpenShortcut(path);
            shortcut.TargetPath = Target;
            shortcut.WorkingDirectory = Path.GetDirectoryName(Target);
            shortcut.Save();
        }

        internal static string StartupFile()
        {
            string folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup,
                Environment.SpecialFolderOption.DoNotVerify);
            if (String.IsNullOrEmpty(folder)) throw new DirectoryNotFoundException();
            return Path.Combine(folder, "Quota Rings.lnk");
        }

        internal static bool StartupEnabled(string path)
        {
            if (!File.Exists(path)) return false;
            dynamic shortcut = OpenShortcut(path);
            if (!String.Equals((string)shortcut.TargetPath, Target, StringComparison.OrdinalIgnoreCase)
                || !String.IsNullOrEmpty((string)shortcut.Arguments))
                throw new InvalidDataException("启动文件夹已有同名快捷方式，请先检查该文件。");
            return true;
        }

        internal static void SetStartup(string path, bool enabled)
        {
            if (StartupEnabled(path) == enabled) return;
            if (!enabled)
            {
                File.Delete(path);
                return;
            }
            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".lnk");
            try
            {
                SaveShortcut(temp);
                File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // The verification mode is only used on an ephemeral Windows runner with synthetic data.
        static int Verify(string output)
        {
            Storage.Folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var p = new Profile { Name = "Demo", Server = "https://example.invalid" };
            var value = Guid.NewGuid().ToString("N");
            p.SetKey(value);
            if (p.Key() != value || p.Secret.Contains(value)) throw new Exception("Credential protection");
            const string fixture = @"{""current_user"":{""daily_limit"":1000000},""current_date"":""2026-04-14"",
                ""timezone"":""Asia/Shanghai"",""today_used_tokens"":270000,""today_requests"":3,
                ""recent_logs"":[{""id"":1,""timestamp"":""2026-04-13T17:00:00Z"",""model"":""Nova"",""status_code"":200,""total_tokens"":105000,""charged_cny"":0.23},
                {""id"":2,""timestamp"":""2026-04-14T01:04:00+08:00"",""model"":""gpt-5.4"",""status_code"":200,""total_tokens"":80000,""input_tokens"":70000,""output_tokens"":10000},
                {""id"":3,""timestamp"":""2026-04-14T02:30:00+08:00"",""model"":""Nova"",""status_code"":200,""total_tokens"":85000,""charged_cny"":0.10}]}";
            var sample = Sources.Decode(p, Storage.Json().Deserialize<System.Collections.Generic.Dictionary<string, object>>(fixture));
            var saved = new Archive();
            saved.Apply(sample);
            Storage.Save("test", saved);
            saved = Storage.Load("test", new Archive());
            saved.Apply(sample);
            var day = saved.Days["2026-04-14"];
            if (saved.Display() != "73%" || day.Calls.Count != 3 || day.Models().Count() != 2 ||
                day.Models().First().Tokens != 190000 || day.Models().First().Count != 2 || saved.History.Count != 1)
                throw new Exception("Model history");
            var prices = RateBook.Load();
            if (day.Models(prices).First().Spend.Label(2) != "实扣 ¥0.3300" ||
                day.Models(prices).Last().Spend.Label(1) != "API 估算 $0.3250") throw new Exception("Model costs");
            prices.Set("Nova",new ModelRate { Currency="USD", Input=1, Output=1, Cached=1, Written=1 });
            if (RateBook.Load().Override("Nova") == null || day.Models(prices).First().Spend.Label(2) != "实扣 ¥0.3300")
                throw new Exception("Stored price override");
            ValidateSources(output);
            ValidateStartup();
            ValidateBubbleOutline();
            var app = new Application();
            ValidateUpdateRollback();
            ValidateBubbleHeading();
            var widget = new Widget(true);
            widget.Show();
            for (int i = 1; i <= 13; i++)
                saved.Days["2026-04-" + i.ToString("00")] = new DailyUsage { Tokens = (i * 317000) % 1000000 };
            saved.ResetAt = Sources.Now + 14762;
            saved.Reset = DateTime.Now.AddSeconds(14762).ToString("MM-dd HH:mm");
            foreach (var page in new[] { "widget", "summary", "daily", "day", "trend", "costs", "bubble", "column", "column-bubble", "update" })
            {
                var window = page == "update" ? new UpdatePanel().Preview() : widget.Preview(saved, page);
                window.UpdateLayout();
                var bitmap = new RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(window);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                var fileName = page == "widget" ? output : Path.Combine(Path.GetDirectoryName(output), "Windows-" + page + ".png");
                using (var file = File.Create(fileName)) encoder.Save(file);
                if (page == "update") window.Close();
            }
            widget.Close();
            app.Shutdown();
            Directory.Delete(Storage.Folder, true);
            return 0;
        }

        static void ValidateUpdateRollback()
        {
            string path = Path.Combine(Storage.Folder, "update-fixture.bin");
            File.WriteAllBytes(path, new byte[]{ 10 });
            try {
                UpdateInstaller.Replace(path, new byte[]{ 20 }, () => { throw new IOException("Fixture"); });
                throw new Exception("Missing failed launch");
            } catch (IOException) { }
            if (File.ReadAllBytes(path).Single() != 10) throw new Exception("Failed rollback");
            UpdateInstaller.Replace(path, new byte[]{ 30 }, () => true);
            if (File.ReadAllBytes(path).Single() != 30 || Directory.GetFiles(Storage.Folder, "*.previous").Length != 0)
                throw new Exception("Update did not commit");
        }

        static void ValidateBubbleHeading()
        {
            var item = new TurnDone("codex", "model-with-a-long-readable-name", "整理本周各平台全部额度和费用并生成报告", DateTimeOffset.Now, "title");
            foreach (var mode in new[] { BubbleMode.Title, BubbleMode.Model })
            foreach (double width in new[] { 137.0, 289.0 })
            {
                var line = Widget.BubbleHeading(item, mode, new FontFamily("Segoe UI, Microsoft YaHei UI"));
                var suffix = (System.Windows.Controls.TextBlock)line.Children[0];
                line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var required = suffix.DesiredSize.Width;
                line.Measure(new Size(width, 55));
                line.Arrange(new Rect(0, 0, width, 55));
                if (suffix.Text != "任务跑完" || required <= 0 || suffix.ActualWidth + 0.01 < required ||
                    suffix.TranslatePoint(new Point(suffix.ActualWidth,0), line).X > width + 0.01)
                    throw new Exception("Bubble completion text is clipped");
            }
        }

        static void ValidateBubbleOutline()
        {
            var edge = new Pen(Brushes.White, 0.75);
            foreach (bool above in new[] { true, false })
            foreach (double width in new[] { 198.0, 325.0, 350.0 })
            foreach (double x in new[] { 25.0, width / 2, width - 25 })
            {
                var shape = Widget.BubbleOutline(width, 62, above, x);
                if (shape.GetFlattenedPathGeometry().Figures.Count != 1)
                    throw new Exception("Bubble has a separate pointer");
                for (int dx = -4; dx <= 4; dx++)
                {
                    var neck = new Point(x + dx, above ? 54.5 : 7.5);
                    if (!shape.FillContains(neck) || shape.StrokeContains(edge, neck))
                        throw new Exception("Stroke across bubble pointer");
                }
                var inside = new Point(x, above ? 59.5 : 2.5);
                if (!shape.FillContains(inside) || Widget.BubbleOutline(width, 62, above, null).FillContains(inside))
                    throw new Exception("Bubble pointer orientation");
            }
        }

        static void ValidateStartup()
        {
            string link = Path.Combine(Storage.Folder, "Startup", "Quota Rings.lnk");
            if (StartupEnabled(link)) throw new Exception("Login launch must default to off");
            SetStartup(link, true);
            SetStartup(link, true);
            if (!StartupEnabled(link)) throw new Exception("Login shortcut missing");
            SetStartup(link, false);
            SetStartup(link, false);
            if (File.Exists(link)) throw new Exception("Login shortcut still present");

            dynamic other = OpenShortcut(link);
            other.TargetPath = Assembly.GetExecutingAssembly().Location;
            other.Arguments = "--verify";
            other.Save();
            byte[] before = File.ReadAllBytes(link);
            foreach (bool requested in new[] { true, false })
            {
                try { SetStartup(link, requested); throw new Exception("Shortcut collision ignored"); }
                catch (InvalidDataException) { }
                if (!before.SequenceEqual(File.ReadAllBytes(link))) throw new Exception("Another shortcut changed");
            }
        }

        static void ValidateSources(string output)
        {
            var json = Storage.Json();
            var hub = json.Deserialize<Map>(@"{""response"":{""groups"":[
                {""displayName"":""Gemini Models"",""buckets"":[{""window"":""weekly"",""remainingFraction"":0.65},{""window"":""5h"",""remainingFraction"":0.96}]},
                {""displayName"":""Claude / GPT"",""buckets"":[{""window"":""5h"",""remainingFraction"":0.4}]}]}}");
            var groups = Antigravity.Decode(hub, new System.Collections.Generic.Dictionary<string,string> {
                ["g"] = "Gemini Example", ["c"] = "Claude Example" });
            if (groups["gemini"].Display() != "65%" || groups["partner"].Models.Single() != "Claude Example")
                throw new Exception("Hub quota group");
            groups["gemini"].Select("5 小时");
            if (groups["gemini"].Display() != "96%") throw new Exception("Quota period");

            var settings = Path.Combine(Storage.Folder, "settings.json");
            File.WriteAllText(settings, @"{""theme"":""dark""}");
            ClaudeStatus.ConfigureFile(settings, true);
            ClaudeStatus.ConfigureFile(settings, false);
            if (!File.ReadAllText(settings).Contains("dark")) throw new Exception("Lost settings");
            var occupied = @"{""statusLine"":{""command"":""custom""}}";
            File.WriteAllText(settings, occupied);
            try { ClaudeStatus.ConfigureFile(settings, true); throw new Exception("Existing status line replaced"); }
            catch (InvalidDataException) { }
            if (File.ReadAllText(settings) != occupied) throw new Exception("Settings changed");
            var status = ClaudeStatus.Parse(json.Deserialize<Map>(@"{""model"":{""display_name"":""Claude Example""},
                ""rate_limits"":{""five_hour"":{""used_percentage"":38},""seven_day"":{""used_percentage"":11}}}"));
            if (status.Display() != "62%" || status.Meters.Count != 2) throw new Exception("Claude status");

            SwitchDb.FileName = Path.Combine(Path.GetDirectoryName(output), "switch-fixture.db");
            var option = SwitchDb.Choices().Single();
            var selected = new Profile { Server = option.Server, SwitchId = option.Id };
            if (selected.Key() != "fixture" || SwitchDb.Recent()?[1] != "Nova") throw new Exception("Provider selection");
            var local = new Archive { Zone = "UTC" };
            local.Days.Add("2026-04-14", new DailyUsage { Tokens = 100 });
            SwitchDb.Supplement(selected, local);
            if (local.Days.Values.Single().Models().Single().Tokens != 40) throw new Exception("Proxy log isolation");
            selected.Server = "https://changed.invalid";
            try { selected.Key(); throw new Exception("Changed address accepted"); }
            catch (InvalidDataException) { }
        }
    }
}
