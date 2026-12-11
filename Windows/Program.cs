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

[assembly: AssemblyTitle("Quota Rings")]
[assembly: AssemblyProduct("Quota Rings")]
[assembly: AssemblyVersion("1.3.0.0")]

namespace QuotaRings
{
    static class Program
    {
        static readonly string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "QuotaRings", "QuotaRings.exe");
        static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Quota Rings.lnk");

        [STAThread]
        public static int Main(string[] args)
        {
            bool test = args.Length == 2 && args[0] == "--verify";
            try
            {
                if (test) return Verify(args[1]);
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
                    try { return new Application().Run(new Widget(false)); }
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
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut = shell.CreateShortcut(Shortcut);
            shortcut.TargetPath = Target;
            shortcut.WorkingDirectory = Path.GetDirectoryName(Target);
            shortcut.Save();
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
                ""recent_logs"":[{""id"":1,""timestamp"":""2026-04-13T17:00:00Z"",""model"":""Nova"",""status_code"":200,""total_tokens"":105000},
                {""id"":2,""timestamp"":""2026-04-14T01:04:00+08:00"",""model"":""Atlas"",""status_code"":200,""total_tokens"":80000},
                {""id"":3,""timestamp"":""2026-04-14T02:30:00+08:00"",""model"":""Nova"",""status_code"":200,""total_tokens"":85000}]}";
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
            var app = new Application();
            var widget = new Widget(true);
            widget.Preview(saved, "2026-04-14");
            widget.Show();
            widget.UpdateLayout();
            var bitmap = new RenderTargetBitmap(428, 403, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(widget);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(output)) encoder.Save(file);
            widget.Close();
            app.Shutdown();
            Directory.Delete(Storage.Folder, true);
            return 0;
        }
    }
}
