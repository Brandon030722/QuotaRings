// Compiled only by the Windows test job, with the same WPF sources as the release.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace QuotaRings
{
    partial class Widget
    {
        static void Expect(bool value, string reason) { if (!value) throw new Exception(reason); }

        void VerifyMenu()
        {
            var top = BuildMenu(this).Items.OfType<MenuItem>().ToList();
            Expect(top.Take(3).Select(m => m.Header.ToString()).SequenceEqual(
                new[] { "今日 AI 账单…", "立即刷新", "来源与额度" }), "primary receipt, refresh, source actions");
            Expect(top.All(m => !m.Header.ToString().StartsWith("第 ")) &&
                top[2].Items.OfType<MenuItem>().Count(m => m.Header.ToString().StartsWith("第 ")) == 4,
                "slot controls nested in source menu");
            Expect(top.Any(m => m.Header.Equals("桌面显示") && m.HasItems) &&
                top.Any(m => m.Header.Equals("偏好设置") && m.HasItems) &&
                top.Any(m => m.Header.Equals("任务完成气泡")) && top.Any(m => m.Header.Equals("检查更新…")) &&
                top.Last().Header.Equals("退出 Quota Rings"), "preferences grouped with update and exit visible");
            using (var resource = typeof(Widget).Assembly.GetManifestResourceStream("Receipt.html"))
            using (var reader = new StreamReader(resource))
            {
                var json = ReceiptLedger.Snapshot(slots, values, prices, DateTimeOffset.Now, _ => new Archive());
                var html = ReceiptPreview.Render(reader.ReadToEnd(), json);
                Expect(html.Contains("window.receiptSnapshot") && !html.Contains("__QUOTA_RECEIPT_DATA__"),
                    "receipt template embedded and populated");
            }
        }

        internal async System.Threading.Tasks.Task VerifyLifecycle()
        {
            InitTray();
            VerifyMenu();
            options.Top = true;
            ApplyPriority();
            SelectSlot(0);
            pinned = true;
            var completion = new TurnDone("codex","demo","test",DateTimeOffset.Now,"1");
            Enqueue(completion);
            Expect(inspector.IsVisible && bubble.IsVisible && Topmost,"set up overlay");
            var video = new Window { WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
                ShowInTaskbar=false, ShowActivated=false, Title="Synthetic borderless video" };
            video.Show();
            var handle = new WindowInteropHelper(video).Handle;
            var screen = Screen.FromHandle(handle).Bounds;
            var monitor = DisplayForTest(handle,2);
            SetWindowPos(handle,IntPtr.Zero,screen.Left,screen.Top,screen.Width,screen.Height,0x14);
            Expect(Fullscreen.CoversMonitor(handle,monitor),"borderless monitor coverage");
            // Visibility is sampled from the top-level window at the model center.
            Expect(!Fullscreen.RingExposed(new WindowInteropHelper(this).Handle,-100000,-100000),"off-screen point");
            ShowBubble(BubbleRoute.Left);
            var work = WorkArea(atPointer:true);
            Expect(detachedArea.HasValue && bubble.Height == 56 && Math.Abs(bubble.Left-work.Left-14) < 1 &&
                Math.Abs(bubble.Top+28-work.Top-work.Height/2) < 1 && bubbleTimer.Interval.TotalSeconds == 3,
                "short, centered, detached notification");
            Expect(!bubble.IsActive && !bubble.IsHitTestVisible,"detached notification is passive");
            Expect(bubble.Content is Border viewport && viewport.ClipToBounds && viewport.Child is Canvas,
                "detached bubble clips its sliding content");
            SetFullscreen(true);
            Expect(options.Top && !Topmost && !inspector.IsVisible && !bubble.IsVisible,"yield overlays");
            Enqueue(completion);
            Expect(!bubble.IsVisible && pending.Count == 0,"no deferred bubbles");
            SetWindowPos(handle,IntPtr.Zero,screen.Left,screen.Top,screen.Width,screen.Height-60,0x14);
            Expect(!Fullscreen.CoversMonitor(handle,monitor),"ordinary window");
            video.Close();
            SetFullscreen(false);
            Expect(Topmost && inspector.IsVisible && pinned,"restore user preferences");
            SelectSlot(-1);
            options.Top = false;
            ApplyPriority();
            SetFullscreen(true);
            SetFullscreen(false);
            Expect(!Topmost,"do not enable topmost");
            Enqueue(new TurnDone("unlisted","demo","test",DateTimeOffset.Now,"2"));
            Expect(detachedArea.HasValue && bubble.IsVisible && bubble.Topmost && !Topmost,"missing source and independent level");
            Close();
            await Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            Expect(!IsVisible && tray.Visible && !exiting && !bubble.IsVisible,"close to tray");
            Enqueue(completion);
            Expect(!bubble.IsVisible && pending.Count == 0,"manual hide stays quiet");
            var delta = new ConversationChanges();
            delta.Record("codex","demo",DateTimeOffset.Now,"sample",new TokenParts {Input=7,Output=5});
            ApplyConversations(delta);
            Expect(values[0].Days.Values.Sum(d => d.Tokens) == 12,"tray accounting");
            RevealWidget();
            WindowState = WindowState.Minimized;
            await Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            Expect(!IsVisible && tray.Visible,"minimize to tray");
            RevealWidget();
            Expect(IsVisible && WindowState == WindowState.Normal && !Topmost,"restore after minimize");
            Console.WriteLine("PASS real WPF fullscreen, bubbles, pinned detail, tray, accounting and restore");
        }

        [DllImport("user32.dll", EntryPoint="MonitorFromWindow")]
        static extern IntPtr DisplayForTest(IntPtr h, uint mode);
        internal bool TrayDisposed => tray == null && exiting;
    }

    static class LifecycleTest
    {
        // The packaged resource comes from the distribution EXE, not this test's
        // own resources. Exercise the .NET Framework serializer and HTTP handoff.
        static int ServeReceipt()
        {
            var file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "QuotaRings-Windows.exe");
            var installer = System.Reflection.Assembly.Load(File.ReadAllBytes(file));
            using (var reader = new StreamReader(installer.GetManifestResourceStream("Receipt.html")))
            {
                var local = new Archive();
                local.Days["2026-12-15"] = new DailyUsage { Requests = 1 };
                var usage = local.Days["2026-12-16"] = new DailyUsage { Tokens = 15000, Requests = 1 };
                usage.AddCall("sample", new UsageCall { Model = "gpt-5.4", Tokens = usage.Tokens,
                    Bill = new UsageBill { Parts = new TokenParts { Input = 8000, Cached = 5000, Output = 2000 } } });
                var gateway = new Archive();
                var paid = gateway.Days["2026-12-16"] = new DailyUsage { Tokens = 9000, Requests = 1,
                    Reported = new Money { Origin = Money.Charged, Currency = "USD", Value = 18.70 } };
                paid.AddCall("other", new UsageCall { Model = "gemini-3-pro", Tokens = paid.Tokens,
                    Bill = new UsageBill { Reported = paid.Reported } });
                var json = ReceiptLedger.Snapshot(
                    new[] { Profile.Builtin("codex"), new Profile { Name = "Demo", Series = "test" } },
                    new[] { local, gateway }, new RateBook(), new DateTimeOffset(2026,12,16,19,40,0,TimeSpan.Zero),
                    _ => new Archive());
                return ReceiptPreview.Show(ReceiptPreview.Render(reader.ReadToEnd(), json),
                    url => { Console.WriteLine(url); Console.Out.Flush(); }, TimeSpan.FromSeconds(35)) ? 0 : 1;
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--receipt") return ServeReceipt();
            Storage.Folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var widget = new Widget(true);
            bool success = false;
            app.MainWindow = widget;
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async () => {
                try { await widget.VerifyLifecycle(); success = true; }
                catch (Exception ex) { Console.Error.WriteLine(ex); }
                finally { widget.ExitWidget(); }
            }));
            app.Run(widget);
            return success && widget.TrayDisposed ? 0 : 1;
        }
    }
}
