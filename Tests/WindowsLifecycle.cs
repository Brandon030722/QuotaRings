// Compiled only by the Windows test job, with the same WPF sources as the release.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace QuotaRings
{
    partial class Widget
    {
        static void Expect(bool value, string reason) { if (!value) throw new Exception(reason); }

        internal async System.Threading.Tasks.Task VerifyLifecycle()
        {
            InitTray();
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
            Close();
            await Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            Expect(!IsVisible && tray.Visible && !exiting,"close to tray");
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
        [STAThread]
        public static int Main()
        {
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
