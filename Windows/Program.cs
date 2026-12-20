using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Map = System.Collections.Generic.Dictionary<string, object>;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyTitle("Quota Rings")]
[assembly: AssemblyProduct("Quota Rings")]
[assembly: AssemblyVersion("1.6.14.0")]
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace QuotaRings
{
    static class Program
    {
        internal static readonly string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "QuotaRings", "QuotaRings.exe");
        const string RevealEvent = @"Local\QuotaRings.Widget.Reveal";
        static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Quota Rings.lnk");

        [STAThread]
        public static int Main(string[] args)
        {
            PhoneRelay.EnsureTls();
            bool test = args.Length == 2 && args[0] == "--verify";
            if (args.Length >= 2 && args[0] == "--relay-fixture") return RunRelayFixture(args);
            if (args.Length == 1 && args[0] == "--claude-status") return ClaudeStatus.Receive();
            try
            {
                if (test) return Verify(args[1]);
                if (args.Length == 3 && args[0] == "--apply-update") return UpdateInstaller.Apply(args[1],args[2]);
                using (var mutex = new Mutex(false, @"Local\QuotaRings.Widget"))
                {
                    bool acquired;
                    try { acquired = mutex.WaitOne(0); } catch (AbandonedMutexException) { acquired = true; }
                    bool installed = String.Equals(Assembly.GetExecutingAssembly().Location, Target, StringComparison.OrdinalIgnoreCase);
                    if (!acquired)
                    {
                        if (installed && EventWaitHandle.TryOpenExisting(RevealEvent, out var signal)) {
                            using (signal) signal.Set();
                            return 0;
                        }
                        MessageBox.Show("Quota Rings 正在运行。安装前请右键托盘图标，选择「退出 Quota Rings」。");
                        return 0;
                    }
                    if (!installed)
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
                        // Reopening the Start-menu shortcut restores the existing process.
                        using (var reveal = new EventWaitHandle(false, EventResetMode.AutoReset, RevealEvent)) {
                            var waiter = ThreadPool.RegisterWaitForSingleObject(reveal, (state, timedOut) => {
                                app.Dispatcher.BeginInvoke(new Action(widget.RevealWidget));
                            }, null, Timeout.Infinite, false);
                            try { return app.Run(widget); }
                            finally { waiter.Unregister(null); }
                        }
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
            ValidatePhoneSync();
            ValidateWallpaperBlur();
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
            var testMenu = new System.Windows.Controls.ContextMenu();
            testMenu.Items.Add(new System.Windows.Controls.MenuItem { Header = "手机同步", IsChecked = true });
            testMenu.Items.Add(new System.Windows.Controls.Separator());
            FluentTheme.StyleContextMenu(testMenu);
            var profilePreview = new ProfileForm(null) { Owner = widget };
            profilePreview.Show();
            profilePreview.UpdateLayout();
            var profileBmp = new RenderTargetBitmap((int)profilePreview.ActualWidth, (int)profilePreview.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            profileBmp.Render(profilePreview);
            var profileEncoder = new PngBitmapEncoder();
            profileEncoder.Frames.Add(BitmapFrame.Create(profileBmp));
            using (var file = File.Create(Path.Combine(Path.GetDirectoryName(output), "Windows-profile.png")))
                profileEncoder.Save(file);
            profilePreview.Close();
            var phonePreview = new PhoneSetupWindow(widget.BuildPhoneSnapshot) { Owner = widget };
            phonePreview.PreviewForVerify();
            phonePreview.Show();
            phonePreview.UpdateLayout();
            var phoneBmp = new RenderTargetBitmap((int)phonePreview.Width, (int)phonePreview.Height, 96, 96, PixelFormats.Pbgra32);
            phoneBmp.Render(phonePreview);
            var phoneEncoder = new PngBitmapEncoder();
            phoneEncoder.Frames.Add(BitmapFrame.Create(phoneBmp));
            using (var file = File.Create(Path.Combine(Path.GetDirectoryName(output), "Windows-phone.png")))
                phoneEncoder.Save(file);
            phonePreview.Close();

            // Render our new Dual-Ring Widget, Dual-Ring Inspector, Dark-Glass QuickMenu, and Live2D-Style Studio Console
            var dualDemo = new Archive
            {
                Updated = Sources.Now,
                Unit = "%",
                Label = "每周",
                Model = "Gemini Neon (XHigh)",
                Value = 24,
                ResetAt = Sources.Now + 21420,
                Reset = DateTime.Now.AddSeconds(21420).ToString("MM-dd HH:mm"),
                Meters = new System.Collections.Generic.List<Meter>
                {
                    new Meter { Name = "5 小时", Value = 94, ResetAt = Sources.Now + 15120 },
                    new Meter { Name = "每周", Value = 24, ResetAt = Sources.Now + 21420 }
                },
                Models = new System.Collections.Generic.List<string> { "Gemini Neon (XHigh)", "Gemini Carbon (High)" }
            };
            dualDemo.Days[DateTime.Now.ToString("yyyy-MM-dd")] = saved.Days["2026-04-14"];
            widget.ValuesSnapshot[0] = new Archive
            {
                Updated = Sources.Now, Unit = "%", Label = "5 小时", Value = 78,
                Meters = new System.Collections.Generic.List<Meter>
                {
                    new Meter { Name = "5 小时", Value = 78, ResetAt = Sources.Now + 11200 },
                    new Meter { Name = "每周", Value = 64, ResetAt = Sources.Now + 180000 }
                }
            };
            widget.ValuesSnapshot[1] = dualDemo;
            widget.ValuesSnapshot[2] = new Archive
            {
                Updated = Sources.Now, Unit = "%", Label = "每周", Value = 97,
                Meters = new System.Collections.Generic.List<Meter>
                {
                    new Meter { Name = "5 小时", Value = 100, ResetAt = null },
                    new Meter { Name = "每周", Value = 97, ResetAt = Sources.Now + 420000 }
                }
            };
            widget.SlotsSnapshot[3] = Profile.Builtin("claude");
            widget.ValuesSnapshot[3] = new Archive
            {
                Updated = Sources.Now, Unit = "%", Label = "5 小时", Value = 14,
                Meters = new System.Collections.Generic.List<Meter>
                {
                    new Meter { Name = "5 小时", Value = 14, ResetAt = Sources.Now + 4800 },
                    new Meter { Name = "每周", Value = 48, ResetAt = Sources.Now + 240000 }
                }
            };

            widget.SetDockEdge(SnapEdge.None, false);
            widget.SetCompactMode(false);
            widget.SetRingStyle("A");
            widget.UpdateLayout();
            var dualWidgetBmp = new RenderTargetBitmap((int)widget.Width, (int)widget.Height, 96, 96, PixelFormats.Pbgra32);
            dualWidgetBmp.Render(widget);
            var dwEnc = new PngBitmapEncoder();
            dwEnc.Frames.Add(BitmapFrame.Create(dualWidgetBmp));
            using (var file = File.Create(Path.Combine(Path.GetDirectoryName(output), "Windows-dual-widget.png")))
                dwEnc.Save(file);

            var dualInsp = widget.Preview(dualDemo, "summary");
            dualInsp.UpdateLayout();
            var diBmp = new RenderTargetBitmap((int)dualInsp.Width, (int)dualInsp.Height, 96, 96, PixelFormats.Pbgra32);
            diBmp.Render(dualInsp);
            var diEnc = new PngBitmapEncoder();
            diEnc.Frames.Add(BitmapFrame.Create(diBmp));
            using (var file = File.Create(Path.Combine(Path.GetDirectoryName(output), "Windows-dual-inspector.png")))
                diEnc.Save(file);

            var qm = new QuickMenuWindow(widget, 1);
            qm.Left = 100; qm.Top = 100;
            qm.Show();
            qm.UpdateLayout();
            var qmBmp = new RenderTargetBitmap((int)Math.Ceiling(qm.ActualWidth), (int)Math.Ceiling(qm.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            qmBmp.Render(qm);
            var qmEnc = new PngBitmapEncoder();
            qmEnc.Frames.Add(BitmapFrame.Create(qmBmp));
            using (var file = File.Create(Path.Combine(Path.GetDirectoryName(output), "Windows-quickmenu.png")))
                qmEnc.Save(file);
            qm.Close();

            // Re-populate all 4 dual-ring demo slots before rendering Studio Console preview
            widget.ValuesSnapshot[0] = new Archive
            {
                Updated = Sources.Now, Unit = "%", Label = "5 小时", Value = 78,
                Meters = new System.Collections.Generic.List<Meter>
                {
                    new Meter { Name = "5 小时", Value = 78, ResetAt = Sources.Now + 11200 },
                    new Meter { Name = "每周", Value = 64, ResetAt = Sources.Now + 180000 }
                }
            };
            widget.ValuesSnapshot[1] = dualDemo;
            widget.ValuesSnapshot[2] = new Archive
            {
                Updated = Sources.Now, Unit = "%", Label = "每周", Value = 97,
                Meters = new System.Collections.Generic.List<Meter>
                {
                    new Meter { Name = "5 小时", Value = 100, ResetAt = null },
                    new Meter { Name = "每周", Value = 97, ResetAt = Sources.Now + 420000 }
                }
            };
            widget.SlotsSnapshot[3] = Profile.Builtin("claude");
            widget.ValuesSnapshot[3] = new Archive
            {
                Updated = Sources.Now, Unit = "%", Label = "5 小时", Value = 14,
                Meters = new System.Collections.Generic.List<Meter>
                {
                    new Meter { Name = "5 小时", Value = 14, ResetAt = Sources.Now + 4800 },
                    new Meter { Name = "每周", Value = 48, ResetAt = Sources.Now + 240000 }
                }
            };

            var studio = new StudioWindow(widget, 0);
            studio.Show();
            studio.UpdateLayout();
            var stContent = (FrameworkElement)studio.Content;
            var stBmp = new RenderTargetBitmap((int)Math.Ceiling(stContent.ActualWidth), (int)Math.Ceiling(stContent.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            stBmp.Render(stContent);
            var stEnc = new PngBitmapEncoder();
            stEnc.Frames.Add(BitmapFrame.Create(stBmp));
            using (var file = File.Create(Path.Combine(Path.GetDirectoryName(output), "Windows-studio-display.png")))
                stEnc.Save(file);

            studio.SelectTab(1);
            studio.UpdateLayout();
            var stBmp2 = new RenderTargetBitmap((int)Math.Ceiling(stContent.ActualWidth), (int)Math.Ceiling(stContent.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            stBmp2.Render(stContent);
            var stEnc2 = new PngBitmapEncoder();
            stEnc2.Frames.Add(BitmapFrame.Create(stBmp2));
            using (var file = File.Create(Path.Combine(Path.GetDirectoryName(output), "Windows-studio-sources.png")))
                stEnc2.Save(file);
            studio.Close();

            ValidateEdgeClamp(widget);
            widget.Close();
            app.Shutdown();
            Directory.Delete(Storage.Folder, true);
            return 0;
        }

        static void ValidateEdgeClamp(Widget widget)
        {
            var rightMost = System.Windows.Forms.Screen.AllScreens
                .OrderByDescending(s => s.WorkingArea.Right)
                .First();
            int px = rightMost.WorkingArea.Left + rightMost.WorkingArea.Width / 2;
            int py = rightMost.WorkingArea.Top + rightMost.WorkingArea.Height / 2;
            Point clamped = widget.ClampDragPositionForTest(100000, -100000, px, py);
            var src = PresentationSource.FromVisual(widget);
            double scaleX = src?.CompositionTarget != null ? src.CompositionTarget.TransformFromDevice.M11 : 1.0;
            double scaleY = src?.CompositionTarget != null ? src.CompositionTarget.TransformFromDevice.M22 : 1.0;
            double rightEdge = rightMost.WorkingArea.Right / scaleX;
            double topEdge = rightMost.WorkingArea.Top / scaleY;
            if (clamped.X + widget.Width > rightEdge - 1.5 || clamped.Y < topEdge + 1.5)
                throw new Exception("Outer screen clamp failed");
        }

        static byte[] HexToBytes(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length % 2 != 0) throw new ArgumentException("无效的 Hex 字符串");
            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return bytes;
        }

        // 离线加密/解密互通验证入口，不修改用户数据也不访问网络
        static int RunRelayFixture(string[] args)
        {
            try
            {
                string op = args[1];
                if (op == "encrypt" && args.Length >= 7)
                {
                    RelayLink link = RelayLink.ParsePairing(args[2] + "." + args[3]);
                    byte[] nonce = HexToBytes(args[4]);
                    long sent = long.Parse(args[5], CultureInfo.InvariantCulture);
                    string outFile = args[6];
                    var rings = new[]
                    {
                        new SyncRing { Icon = "codex", Level = 0.84, Time = sent - 15, Reset = sent + 14400 },
                        new SyncRing { Icon = "gemini", Level = 0.96, Time = sent - 10, Reset = sent + 3600 },
                        new SyncRing { Icon = "openRouter", Level = 1.0, Time = sent - 5, Amount = 12.34, Unit = "USD" },
                        new SyncRing { Icon = "gateway", Level = 1.0, Time = sent - 2, Amount = 56.78, Unit = "CNY" }
                    };
                    var snapshot = new SyncSnapshot(rings);
                    string message = snapshot.Encrypt(link, sent, nonce);
                    var envelope = new Map
                    {
                        ["event"] = "message",
                        ["topic"] = "qrg_" + link.Channel,
                        ["message"] = message
                    };
                    var result = new Map
                    {
                        ["channel"] = link.Channel,
                        ["link"] = link.Channel + "." + args[3].ToLowerInvariant(),
                        ["topic"] = "qrg_" + link.Channel,
                        ["message"] = message,
                        ["envelope"] = envelope
                    };
                    File.WriteAllText(outFile, Storage.Json().Serialize(result), new UTF8Encoding(false));
                    return 0;
                }
                if (op == "decrypt" && args.Length >= 6)
                {
                    RelayLink link = RelayLink.ParsePairing(args[2] + "." + args[3]);
                    string envelopeJson = File.ReadAllText(args[4], Encoding.UTF8);
                    long nowSec = long.Parse(args[5], CultureInfo.InvariantCulture);
                    SyncSnapshot snapshot = SyncSnapshot.DecryptEnvelope(envelopeJson, link, nowSec);
                    if (snapshot.Rings.Length != 4) return 2;
                    return 0;
                }
                return 2;
            }
            catch (Exception ex)
            {
                if (args.Length >= 7 && args[1] == "encrypt")
                    try { File.WriteAllText(args[6] + ".error", ex.ToString(), new UTF8Encoding(false)); } catch (Exception) { }
                return 1;
            }
        }

        static void ValidateWallpaperBlur()
        {
            const int w = 64, h = 48;
            byte[] buf = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                byte v = x < w / 2 ? (byte)0 : (byte)255;
                int idx = (y * w + x) * 4;
                buf[idx + 0] = v;
                buf[idx + 1] = v;
                buf[idx + 2] = v;
                buf[idx + 3] = 128;
            }
            byte[] blurred = WallpaperBackdrop.BoxBlurBgra(buf, w, h, 6, 3);
            if (blurred == null || blurred.Length != buf.Length) throw new Exception("Wallpaper blur size mismatch");
            int midIdx = (24 * w + 31) * 4;
            if (blurred[midIdx] <= 20 || blurred[midIdx] >= 235) throw new Exception("Wallpaper blur failed to soften edge");
            if (blurred[3] != 255 || blurred[midIdx + 3] != 255) throw new Exception("Wallpaper blur alpha must be opaque");
            int cornerIdx = (0 * w + 0) * 4;
            int rightIdx = ((h - 1) * w + (w - 1)) * 4;
            if (blurred[cornerIdx] > 5 || blurred[rightIdx] < 250) throw new Exception("Wallpaper blur edge clamping failed");
        }

        static void ValidatePhoneSync()
        {
            byte[] key = HexToBytes("808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9f");
            byte[] nonce = HexToBytes("070000004041424344454647");
            byte[] aad = HexToBytes("50515253c0c1c2c3c4c5c6c7");
            byte[] plain = Encoding.ASCII.GetBytes("Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.");
            byte[] expectedCipher = HexToBytes("d31a8d34648e60db7b86afbc53ef7ec2a4aded51296e08fea9e2b5a736ee62d63dbea45e8ca9671282fafb69da92728b1a71de0a9e060b2905d6a5b67ecd3b3692ddbd7f2d778b8c9803aee328091b58fab324e4fad675945585808b4831d7bc3ff4def08e4b7a9de576d26586cec64b6116");
            byte[] expectedTag = HexToBytes("1ae10b594f09e26a7e902ecbd0600691");
            byte[] sealedPayload = ChaCha20Poly1305.Encrypt(key, nonce, plain, aad);
            if (!sealedPayload.Take(expectedCipher.Length).SequenceEqual(expectedCipher) ||
                !sealedPayload.Skip(expectedCipher.Length).SequenceEqual(expectedTag))
                throw new Exception("RFC 8439 vector mismatch");
            if (!ChaCha20Poly1305.Decrypt(key, nonce, sealedPayload, aad).SequenceEqual(plain))
                throw new Exception("RFC 8439 decrypt mismatch");

            var link = new RelayLink();
            PhoneRelay.SaveLink(link);
            string rawLinkJson = File.ReadAllText(Path.Combine(Storage.Folder, "phone-relay.json"));
            string secretHex = BitConverter.ToString(link.Secret).Replace("-", "").ToLowerInvariant();
            if (rawLinkJson.Contains(secretHex)) throw new Exception("Relay secret persisted in plaintext");
            RelayLink loaded = PhoneRelay.LoadLink();
            if (loaded.Channel != link.Channel || !loaded.Secret.SequenceEqual(link.Secret))
                throw new Exception("Relay link DPAPI roundtrip failed");
            PhoneRelay.Stop();
            if (PhoneRelay.IsConnected()) throw new Exception("Relay stop failed");

            string sampleUri = link.PairingUriWithChallenge(Guid.NewGuid().ToString("N").ToLowerInvariant());
            QrCode qr = QrCode.EncodeText(sampleUri);
            if (qr.Version < 7 || qr.Size < 45 || !qr.GetModule(0, 0) || !qr.GetModule(3, 3) || qr.GetModule(1, 1))
                throw new Exception("QrCode validation failed");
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
