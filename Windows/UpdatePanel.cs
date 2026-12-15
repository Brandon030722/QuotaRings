using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace QuotaRings
{
    sealed class UpdatePanel
    {
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly UpdateReminders reminders;
        readonly StackPanel content = new StackPanel { Margin = new Thickness(23,20,23,18) };
        Window window;
        DesktopUpdate offer;
        CancellationTokenSource operation;
        bool interactive, installing;
        static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        readonly Func<bool> deferOffer;
        DesktopUpdate pending;

        public UpdatePanel(Func<bool> deferOffer = null)
        {
            this.deferOffer = deferOffer;
            try { reminders = Storage.Load("updates", new UpdateReminders()) ?? new UpdateReminders(); }
            catch { reminders = new UpdateReminders(); }
            timer.Tick += delegate { Schedule(); Check(false); };
        }

        void Schedule()
        {
            timer.Stop();
            long remaining = reminders.Until - Now;
            timer.Interval = TimeSpan.FromSeconds(remaining > 0 && remaining < UpdateReminders.Seconds
                ? remaining : UpdateReminders.Seconds);
            timer.Start();
        }

        public void Start(bool updated)
        {
            Schedule();
            if (updated) Draw("更新完成", "已重新启动 Quota Rings " + DesktopUpdate.Current + "。", "done");
            else Check(false);
        }

        public void Stop()
        {
            timer.Stop();
            operation?.Cancel();
            pending = null;
            offer = null;
            if (window != null && !installing) window.Close();
        }

        void Dismiss(bool skip)
        {
            if (offer != null)
            {
                if (skip) reminders.Skip = offer.VersionName;
                else { reminders.Later = offer.VersionName; reminders.Until = Now + UpdateReminders.Seconds; Schedule(); }
                offer = null;
                try { Storage.Save("updates", reminders); }
                catch { MessageBox.Show("无法保存更新提醒设置，本次选择仅在当前运行期间生效。"); }
            }
            window?.Close();
        }

        public void ResumeOffer()
        {
            if (pending == null || window != null || deferOffer?.Invoke() == true) return;
            var release = pending;
            pending = null;
            ShowOffer(release);
        }

        void ShowOffer(DesktopUpdate release)
        {
            offer = release;
            Draw("发现新版本 " + release.VersionName, "当前版本 " + DesktopUpdate.Current + "\n\n" + release.Notes, "offer");
        }

        public async void Check(bool manual)
        {
            if (window != null) { if (manual) window.Activate(); return; }
            if (operation != null) {
                if (manual) { interactive = true; Checking(); }
                return;
            }
            pending = null;
            interactive = manual;
            if (manual) Checking();
            var current = operation = new CancellationTokenSource();
            try
            {
                var release = await DesktopUpdate.Latest(current.Token);
                if (current.IsCancellationRequested) return;
                if (release == null)
                {
                    if (interactive) Draw("已是最新版本", "当前使用 Quota Rings " + DesktopUpdate.Current + "。", "done");
                }
                else if (reminders.Show(release.VersionName, interactive, Now))
                {
                    if (!interactive && deferOffer?.Invoke() == true) pending = release;
                    else ShowOffer(release);
                }
            }
            catch (Exception ex)
            {
                if (interactive && !current.IsCancellationRequested) Failure(ex);
            }
            finally { End(current); }
        }

        void Checking() => Draw("正在检查更新", "正在查询 GitHub 正式版…", "busy");

        void End(CancellationTokenSource current)
        {
            if (operation == current) operation = null;
            current.Dispose();
        }

        void Failure(Exception e) => Draw("更新未完成", e is InvalidDataException ?
            "未能通过发布校验，已停止更新。请稍后重试。" : "请检查网络连接和本地存储权限，再重试。", "failed");

        async void Install()
        {
            if (operation != null || offer == null) return;
            var update = offer;
            offer = null;
            var current = operation = new CancellationTokenSource();
            Draw("正在下载 " + update.VersionName, "正在下载并校验安装包，可随时取消。", "busy");
            try
            {
                var bytes = await update.Download(current.Token);
                if (current.IsCancellationRequested) return;
                installing = true;
                Draw("正在安装 " + update.VersionName, "校验通过，更新完成后将自动重启。", "install");
                await UpdateInstaller.Start(bytes, update.Signature);
            }
            catch (Exception ex)
            {
                installing = false;
                if (!current.IsCancellationRequested) Failure(ex);
            }
            finally { End(current); }
        }

        Window Create()
        {
            var w = new Window { Width = 418, Title = "Quota Rings · 软件更新", ShowInTaskbar = true,
                ShowActivated = interactive, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            Glass.Attach(w, content, true);
            w.PreviewKeyDown += (s,e) => { if (e.Key == Key.Escape && !installing) Dismiss(false); };
            w.MouseLeftButtonDown += (s,e) => { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); };
            w.Closing += (s,e) => { if (installing && !Application.Current.Dispatcher.HasShutdownStarted) e.Cancel = true; };
            w.Closed += delegate {
                window = null;
                operation?.Cancel();
                operation = null;
                if (offer != null) Dismiss(false);
                w.Content = null;
                if (content.Parent is Grid g) g.Children.Remove(content);
            };
            return w;
        }

        void Draw(string title, string detail, string state)
        {
            bool prompt = state == "offer";
            if (window == null) window = Create();
            window.Height = prompt ? 263 : 184;
            content.Children.Clear();
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = System.Drawing.Icon.ExtractAssociatedIcon(typeof(UpdatePanel).Assembly.Location);
            if (icon != null)
            {
                using (icon) head.Children.Add(new Image { Width=34, Height=34, Margin=new Thickness(0,0,12,0),
                    Source=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle,
                        Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()) });
            }
            head.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(head);
            content.Children.Add(new ScrollViewer {
                Margin = new Thickness(0,12,0,12), Height = prompt ? 128 : 49,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, Foreground = Glass.White(225),
                                          FontSize = 14, LineHeight = 21 }
            });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            content.Children.Add(row);
            void Button(string label, Action action, bool primary = false)
            {
                var b = new Button { Content=label, IsDefault=primary, FontSize=13, Height=34,
                    Padding=new Thickness(13,0,13,0), Margin=new Thickness(8,0,0,0), BorderThickness=new Thickness(0),
                    Foreground=primary ? Brushes.Black : Brushes.White, Background=primary ? Glass.Mint : Glass.White(42) };
                b.Click += delegate { action(); };
                row.Children.Add(b);
            }
            if (prompt) {
                Button("跳过此版本", () => Dismiss(true));
                Button("稍后提醒", () => Dismiss(false));
                Button("立即更新", Install, true);
            } else if (state != "install") {
                Button(state == "busy" ? "取消" : "关闭", () => Dismiss(false));
                if (state == "failed") Button("重试", () => { Dismiss(false); Check(true); }, true);
            }
            if (!window.IsVisible) window.Show();
        }

        internal Window Preview()
        {
            Draw("发现新版本 1.6.9", "当前版本 " + DesktopUpdate.Current +
                "\n\n启动后自动检查新版本，有更新时提醒你。\n可以稍后提醒，或跳过这次更新。", "offer");
            return window;
        }
    }
}
