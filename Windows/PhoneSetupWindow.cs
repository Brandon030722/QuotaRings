using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static QuotaRings.Glass;

namespace QuotaRings
{
    // 手机扫码配对与同步管理窗口（沿用桌面磨砂玻璃风格）
    internal sealed class PhoneSetupWindow : Window
    {
        private enum MobilePlatform
        {
            Android,
            IPhone,
            Harmony
        }

        private const string AndroidApkUrl = "https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Android.apk";
        private const string IPhoneScriptUrl = "https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRingsGo.js";
        private const string MobileDocsBaseUrl = "https://github.com/Brandon030722/QuotaRings/blob/main/";

        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();

        private readonly Func<SyncSnapshot> readSnapshot;
        private readonly Grid root = new Grid { Margin = new Thickness(24, 20, 24, 18) };
        private readonly StackPanel leftPane = new StackPanel();
        private readonly Grid rightPane = new Grid();
        private readonly TextBlock headerTitle = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
        private readonly TextBlock headerSubtitle = new TextBlock { FontSize = 12, Foreground = Muted, Margin = new Thickness(0, 3, 0, 0) };
        private readonly Border stopButtonHost = new Border { Visibility = Visibility.Collapsed };
        private readonly Border statusIcon = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock statusText = new TextBlock { FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private TextBlock doneBtnText;
        private readonly DispatcherTimer pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        private readonly DispatcherTimer statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };

        private MobilePlatform platform = MobilePlatform.Android;
        private bool connected;
        private bool busy;
        private bool failed;
        private bool showingDownload;
        private string activeLink;
        private string customStatus = "";
        private RelayLink pendingPair;
        private string pendingChallenge;
        private DateTimeOffset pendingExpiresAt;
        private int pollFailures;
        private bool pollingNow;
        private DispatcherTimer clipboardTimer;

        public PhoneSetupWindow(Func<SyncSnapshot> readSnapshot)
        {
            this.readSnapshot = readSnapshot;
            Title = "Quota Rings · 连接手机";
            Width = 590;
            Height = 472;
            ShowInTaskbar = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Attach(this, root, true);

            MouseLeftButtonDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch (Exception) { }
                }
            };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Closed += delegate
            {
                CancelPending();
                statusTimer.Stop();
            };

            pollTimer.Tick += async delegate { await PollOnceAsync(); };
            statusTimer.Tick += delegate { RefreshStatusSummary(); };
            statusTimer.Start();

            BuildShell();
            UpdateStateFromDisk();
            RenderAll();
        }

        public void RefreshFromExternal()
        {
            UpdateStateFromDisk();
            RenderAll();
        }

        private void BuildShell()
        {
            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 顶部标题栏
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var headerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            stopButtonHost.Margin = new Thickness(0, 0, 8, 0);
            stopButtonHost.VerticalAlignment = VerticalAlignment.Center;
            headerActions.Children.Add(stopButtonHost);

            var closeBtn = RoundGlyphButton("close", Close, 28);
            closeBtn.VerticalAlignment = VerticalAlignment.Center;
            headerActions.Children.Add(closeBtn);

            DockPanel.SetDock(headerActions, Dock.Right);
            header.Children.Add(headerActions);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(headerTitle);
            titleStack.Children.Add(headerSubtitle);
            header.Children.Add(titleStack);
            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            // 中部左右双栏
            var middle = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
            middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Grid.SetColumn(leftPane, 0);
            middle.Children.Add(leftPane);

            Grid.SetColumn(rightPane, 2);
            middle.Children.Add(rightPane);

            Grid.SetRow(middle, 1);
            layout.Children.Add(middle);

            // 分隔线与状态栏分置，保证底部操作按钮与状态文字水平中线严格对齐
            var statusGroup = new StackPanel();
            statusGroup.Children.Add(new Border { Height = 1, Background = White(36), Margin = new Thickness(0, 0, 0, 10) });

            var statusRow = new DockPanel { MinHeight = 32, LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };

            var doneBtn = PillButton(connected || busy ? "完成" : "暂时跳过", Close, primary: false);
            doneBtnText = (TextBlock)doneBtn.Child;
            doneBtn.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(doneBtn, Dock.Right);
            statusRow.Children.Add(doneBtn);

            var docsBtn = LinkButton("手机教程", OpenDocs);
            docsBtn.Margin = new Thickness(0, 0, 12, 0);
            docsBtn.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(docsBtn, Dock.Right);
            statusRow.Children.Add(docsBtn);

            var indicatorPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            statusIcon.Margin = new Thickness(0, 0, 8, 0);
            indicatorPanel.Children.Add(statusIcon);
            statusText.MaxWidth = 340;
            indicatorPanel.Children.Add(statusText);
            statusRow.Children.Add(indicatorPanel);

            statusGroup.Children.Add(statusRow);
            Grid.SetRow(statusGroup, 2);
            layout.Children.Add(statusGroup);

            // 底部隐私与机制说明
            var footer = new TextBlock
            {
                Text = "Windows 每 5 分钟检查，变化时经 ChaCha20-Poly1305 加密发送到 ntfy.sh，余量不足时自动降频。中转可见网络地址、时间和随机频道名。",
                FontSize = 11,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 16
            };
            Grid.SetRow(footer, 3);
            layout.Children.Add(footer);

            root.Children.Add(layout);
        }

        private void UpdateStateFromDisk()
        {
            if (busy || activeLink != null) return;
            connected = PhoneRelay.IsConnected();
            RefreshStatusSummary();
        }

        private void RefreshStatusSummary()
        {
            if (busy || activeLink != null) return;
            connected = PhoneRelay.IsConnected();
            if (!connected)
            {
                if (!failed && string.IsNullOrEmpty(customStatus)) customStatus = "手机确认后才会开启自动同步";
                RenderStatusBar();
                return;
            }

            try
            {
                PhoneRelay.LoadLink();
            }
            catch (Exception)
            {
                failed = true;
                customStatus = "配对记录无效或损坏，请停止同步后重新连接";
                RenderStatusBar();
                return;
            }

            DeliveryRecord record = PhoneRelay.LoadDelivery();
            if (record != null && record.Failed)
            {
                failed = true;
                customStatus = "上次同步失败，稍后会自动重试";
            }
            else if (record != null && record.Sent > 0)
            {
                failed = false;
                string time = DateTimeOffset.FromUnixTimeSeconds(record.Sent).LocalDateTime.ToString("HH:mm:ss");
                customStatus = "上次同步 " + time;
            }
            else
            {
                failed = false;
                customStatus = "已开启自动同步";
            }
            RenderStatusBar();
        }

        private void RenderAll()
        {
            headerTitle.Text = connected ? "手机同步" : "连接手机";
            headerSubtitle.Text = connected
                ? "已开启自动同步，保持桌面四环运行即可每 5 分钟检查推送"
                : "桌面四环已就绪，手机可在同一频道随时扫码接入";

            stopButtonHost.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
            stopButtonHost.Child = connected ? DestructiveButton("停止同步", ConfirmStop, !busy) : null;
            if (doneBtnText != null) doneBtnText.Text = (connected || busy) ? "完成" : "暂时跳过";

            RenderLeftPane();
            RenderRightPane();
            RenderStatusBar();
        }

        private void RenderStatusBar()
        {
            statusIcon.Background = failed ? Brushes.Orange : Mint;
            statusText.Text = string.IsNullOrEmpty(customStatus) ? "手机确认后才会开启同步" : customStatus;
        }

        private void RenderLeftPane()
        {
            leftPane.Children.Clear();

            // 平台切换分段条
            var tabs = new Grid
            {
                Background = White(18),
                Margin = new Thickness(0, 0, 0, 14)
            };
            tabs.ColumnDefinitions.Add(new ColumnDefinition());
            tabs.ColumnDefinitions.Add(new ColumnDefinition());
            tabs.ColumnDefinitions.Add(new ColumnDefinition());

            var tabHost = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(3),
                Background = White(16),
                Margin = new Thickness(0, 0, 0, 14),
                Child = tabs
            };
            tabs.Background = Brushes.Transparent;
            tabs.Margin = new Thickness(0);

            AddPlatformTab(tabs, 0, "Android", MobilePlatform.Android);
            AddPlatformTab(tabs, 1, "iPhone", MobilePlatform.IPhone);
            AddPlatformTab(tabs, 2, "鸿蒙", MobilePlatform.Harmony);
            leftPane.Children.Add(tabHost);

            if (platform == MobilePlatform.Android)
            {
                AddStep("1", "安装 Android 版", "使用手机相机扫描下载码安装签名 APK（约 120 KB，支持 Android 9+）。");
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(28, -4, 0, 12) };
                actions.Children.Add(PillButton(showingDownload ? "收起下载码" : "显示下载码", ToggleDownloadQr, primary: false, enabled: activeLink == null && !busy));
                var dl = LinkButton("下载 APK", () => OpenUrl(AndroidApkUrl));
                dl.Margin = new Thickness(12, 0, 0, 0);
                actions.Children.Add(dl);
                leftPane.Children.Add(actions);
                AddStep("2", "在应用内扫配对码", "打开 Quota Rings，点「扫描配对码」对准右侧二维码并确认连接。");
                AddStep("3", "添加到桌面", "点应用内的「添加到桌面」，或在系统桌面小组件中放置 Quota Rings。");
            }
            else if (platform == MobilePlatform.IPhone)
            {
                AddStep("1", "存入 iPhone 脚本", "先安装并打开 Scriptable，再把 QuotaRingsGo.js 存入「iCloud 云盘 → Scriptable」。");
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(28, -4, 0, 12) };
                actions.Children.Add(PillButton(showingDownload ? "收起下载码" : "显示脚本下载码", ToggleDownloadQr, primary: false, enabled: activeLink == null && !busy));
                var dl = LinkButton("下载脚本", () => OpenUrl(IPhoneScriptUrl));
                dl.Margin = new Thickness(12, 0, 0, 0);
                actions.Children.Add(dl);
                leftPane.Children.Add(actions);
                AddStep("2", "用 iPhone 相机扫码", "确认 Scriptable 列表已有 QuotaRingsGo，扫码跳转到脚本点「连接」。");
                AddStep("3", "添加中号小组件", "在主屏幕添加中号 Scriptable，编辑并选择 QuotaRingsGo。");
            }
            else
            {
                AddStep("1", "区分鸿蒙系统版本", "HarmonyOS 4 及以下兼容安卓，可直接用左侧 Android 下载码安装 APK。");
                AddStep("2", "HarmonyOS NEXT（5+）安装", "纯血鸿蒙暂不支持直接侧载安装包，请使用仓库中的 HarmonyOS 工程通过 DevEco Studio 签名安装。");
                AddStep("3", "扫码并添加 2×4 服务卡片", "打开鸿蒙版扫描右侧配对码，添加到桌面后轻触卡片底部即可原地即时刷新。");
            }
        }

        private void AddPlatformTab(Grid grid, int col, string title, MobilePlatform target)
        {
            bool active = platform == target;
            var label = new TextBlock
            {
                Text = title,
                FontSize = 12,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = active ? Brushes.Black : Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var item = new Border
            {
                Height = 26,
                CornerRadius = new CornerRadius(7),
                Background = active ? Mint : Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = label
            };
            item.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                if (platform == target) return;
                platform = target;
                showingDownload = false;
                RenderLeftPane();
                RenderRightPane();
            };
            Grid.SetColumn(item, col);
            grid.Children.Add(item);
        }

        private void AddStep(string index, string title, string detail)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var badge = new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(48, 90, 232, 148)),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = index,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Mint,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            DockPanel.SetDock(badge, Dock.Left);
            row.Children.Add(badge);

            var textStack = new StackPanel();
            textStack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            });
            textStack.Children.Add(new TextBlock
            {
                Text = detail,
                FontSize = 11.5,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 16,
                Margin = new Thickness(0, 3, 0, 0)
            });
            row.Children.Add(textStack);
            leftPane.Children.Add(row);
        }

        private void RenderRightPane()
        {
            rightPane.Children.Clear();

            if (showingDownload && platform != MobilePlatform.Harmony)
            {
                string url = platform == MobilePlatform.Android ? AndroidApkUrl : IPhoneScriptUrl;
                string title = platform == MobilePlatform.Android ? "Android APK · 公开下载码" : "iPhone 脚本 · 公开下载码";
                var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                box.Children.Add(new TextBlock
                {
                    Text = title,
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 10)
                });
                box.Children.Add(CreateQrCard(url, 174));
                var nextBtn = PillButton("已安装，下一步", () => { showingDownload = false; RenderLeftPane(); RenderRightPane(); }, primary: false);
                nextBtn.HorizontalAlignment = HorizontalAlignment.Center;
                nextBtn.Margin = new Thickness(0, 12, 0, 0);
                box.Children.Add(nextBtn);
                rightPane.Children.Add(box);
                return;
            }

            if (activeLink != null)
            {
                var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                box.Children.Add(new TextBlock
                {
                    Text = "私密配对码 · 请勿分享",
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 10)
                });
                box.Children.Add(CreateQrCard(activeLink, 174));
                var row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 12, 0, 0)
                };
                row.Children.Add(LinkButton("复制配对链接", CopyPairingLink));
                var hideBtn = LinkButton("隐藏", () => { CancelPending(); RefreshStatusSummary(); RenderAll(); });
                hideBtn.Margin = new Thickness(18, 0, 0, 0);
                row.Children.Add(hideBtn);
                box.Children.Add(row);
                rightPane.Children.Add(box);
                return;
            }

            // 常态卡框
            var card = new Border
            {
                Width = 224,
                Height = 236,
                CornerRadius = new CornerRadius(18),
                Background = White(14),
                BorderBrush = White(32),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(16)
            };
            var cardIcon = GlyphIcon(busy ? "sync" : connected ? "check" : "qr", 30, Mint, 2.1);
            cardIcon.Margin = new Thickness(0, 0, 0, 12);
            stack.Children.Add(cardIcon);
            stack.Children.Add(new TextBlock
            {
                Text = busy ? "正在与中转通信…" : connected ? "已开启自动同步" : "手机确认后开始同步",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14)
            });
            var mainBtn = PillButton(connected ? "显示配对码" : "生成配对码", StartPairOrShow, primary: true, enabled: !busy);
            mainBtn.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(mainBtn);
            if (connected)
            {
                var syncNow = LinkButton("立即同步", SyncNow);
                syncNow.IsEnabled = !busy;
                syncNow.HorizontalAlignment = HorizontalAlignment.Center;
                syncNow.Margin = new Thickness(0, 8, 0, 0);
                stack.Children.Add(syncNow);
            }
            card.Child = stack;
            rightPane.Children.Add(card);
        }

        private Border CreateQrCard(string text, double boxSize)
        {
            QrCode qr = QrCode.EncodeText(text);
            int totalModules = qr.Size + 8;
            int scale = Math.Max(4, (int)Math.Floor(boxSize * 2 / totalModules));
            int px = totalModules * scale;
            byte[] pixels = new byte[px * px * 4];
            for (int y = 0; y < px; y++)
            {
                int my = y / scale - 4;
                for (int x = 0; x < px; x++)
                {
                    int mx = x / scale - 4;
                    bool dark = qr.GetModule(mx, my);
                    byte v = dark ? (byte)0x12 : (byte)0xFF;
                    int idx = (y * px + x) * 4;
                    pixels[idx] = v;
                    pixels[idx + 1] = v;
                    pixels[idx + 2] = v;
                    pixels[idx + 3] = 255;
                }
            }
            var bmp = new WriteableBitmap(px, px, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, px, px), pixels, px * 4, 0);
            bmp.Freeze();

            var img = new Image
            {
                Source = bmp,
                Width = boxSize,
                Height = boxSize,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            return new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(12),
                Child = img
            };
        }

        private void ToggleDownloadQr()
        {
            if (activeLink != null || busy) return;
            showingDownload = !showingDownload;
            RenderLeftPane();
            RenderRightPane();
        }

        private void StartPairOrShow()
        {
            if (busy) return;
            CancelPending();
            showingDownload = false;

            if (PhoneRelay.IsConnected())
            {
                try
                {
                    activeLink = PhoneRelay.LoadLink().PairingUri;
                    failed = false;
                    customStatus = "可使用其他手机继续扫码接入同一频道";
                }
                catch (Exception ex)
                {
                    ReportError(ex);
                }
                RenderAll();
                return;
            }

            var pair = new RelayLink();
            string challenge = Guid.NewGuid().ToString("N").ToLowerInvariant();
            pendingPair = pair;
            pendingChallenge = challenge;
            pendingExpiresAt = DateTimeOffset.UtcNow.AddSeconds(300);
            pollFailures = 0;
            activeLink = pair.PairingUriWithChallenge(challenge);
            failed = false;
            customStatus = "等待手机确认 · 二维码 5 分钟内有效";
            pollTimer.Start();
            RenderAll();
        }

        private async Task PollOnceAsync()
        {
            if (pollingNow || pendingPair == null || pendingChallenge == null) return;
            if (DateTimeOffset.UtcNow >= pendingExpiresAt)
            {
                CancelPending();
                failed = false;
                customStatus = "二维码已过期，请重新生成";
                RenderAll();
                return;
            }

            pollingNow = true;
            RelayLink pair = pendingPair;
            string challenge = pendingChallenge;
            try
            {
                bool joined = await PhoneRelay.CheckJoinedAsync(pair, challenge);
                if (pendingPair != pair || pendingChallenge != challenge) return;
                pollFailures = 0;
                if (joined)
                {
                    pollTimer.Stop();
                    pendingPair = null;
                    pendingChallenge = null;
                    activeLink = null;
                    busy = true;
                    failed = false;
                    customStatus = "手机已确认，正在加密发送首批读数…";
                    RenderAll();
                    try
                    {
                        SyncSnapshot snapshot = readSnapshot();
                        await PhoneRelay.StartAsync(pair, snapshot);
                        connected = true;
                        failed = false;
                        customStatus = "已连接 · 关闭窗口后将继续每 5 分钟检查";
                    }
                    catch (Exception ex)
                    {
                        ReportError(ex);
                    }
                    busy = false;
                    RenderAll();
                }
            }
            catch (Exception ex)
            {
                if (pendingPair != pair) return;
                pollFailures++;
                var syncErr = ex as SyncError;
                if (pollFailures >= 3 || (syncErr != null && syncErr.Code == SyncErrorCode.Limited))
                {
                    CancelPending();
                    ReportError(ex);
                    RenderAll();
                }
            }
            finally
            {
                pollingNow = false;
            }
        }

        private async void SyncNow()
        {
            if (busy) return;
            CancelPending();
            busy = true;
            failed = false;
            customStatus = "正在加密同步…";
            RenderAll();
            try
            {
                SyncSnapshot snapshot = readSnapshot();
                await PhoneRelay.SendAsync(snapshot, automatic: false);
                failed = false;
                customStatus = "四环已同步";
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
            busy = false;
            RenderAll();
        }

        private void ConfirmStop()
        {
            if (busy) return;
            var answer = MessageBox.Show(
                this,
                "停止本机手机同步？手机端会保留上次读数，重新开启需要再次扫码。",
                "停止手机同步",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return;

            CancelPending();
            try
            {
                PhoneRelay.Stop();
                connected = false;
                failed = false;
                customStatus = "已停止同步，重新连接将生成新的配对码";
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
            RenderAll();
        }

        private void CopyPairingLink()
        {
            if (string.IsNullOrEmpty(activeLink)) return;
            try
            {
                var data = new DataObject();
                data.SetData(DataFormats.UnicodeText, activeLink);
                data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(BitConverter.GetBytes(0)));
                data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
                data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
                Clipboard.SetDataObject(data, true);
                uint seq = GetClipboardSequenceNumber();

                clipboardTimer?.Stop();
                clipboardTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
                clipboardTimer.Tick += delegate
                {
                    clipboardTimer.Stop();
                    try
                    {
                        if (GetClipboardSequenceNumber() == seq) Clipboard.Clear();
                    }
                    catch (Exception) { }
                };
                clipboardTimer.Start();

                failed = false;
                customStatus = "已复制私密链接（不写入剪贴板历史），60 秒后自动清除";
            }
            catch (Exception)
            {
                failed = true;
                customStatus = "剪贴板暂时被占用，请重试或直接扫码";
            }
            RenderStatusBar();
        }

        private void CancelPending()
        {
            pollTimer.Stop();
            pendingPair = null;
            pendingChallenge = null;
            activeLink = null;
            pollFailures = 0;
        }

        private void ReportError(Exception ex)
        {
            failed = true;
            var syncErr = ex as SyncError;
            customStatus = syncErr != null ? syncErr.Message : "无法完成同步操作，请检查网络或本机存储。";
        }

        private void OpenDocs()
        {
            string folder = platform == MobilePlatform.Android ? "Android" :
                platform == MobilePlatform.IPhone ? "iOS" : "HarmonyOS";
            OpenUrl(MobileDocsBaseUrl + folder + "/README.md");
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { }
        }

        internal void PreviewForVerify()
        {
            pollTimer.Stop();
            statusTimer.Stop();
            platform = MobilePlatform.IPhone;
            connected = true;
            busy = false;
            failed = false;
            showingDownload = false;
            customStatus = "上次同步 02:53:24";
            RenderAll();
        }

        private static Border RoundGlyphButton(string iconKind, Action action, double size)
        {
            var normal = White(18);
            var b = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size / 2),
                Background = normal,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = GlyphIcon(iconKind, 11, Brushes.White, 1.7)
            };
            b.MouseEnter += delegate { b.Background = White(52); };
            b.MouseLeave += delegate { b.Background = normal; };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; action(); };
            return b;
        }

        private static Border PillButton(string text, Action action, bool primary, bool enabled = true)
        {
            Brush normal = primary ? (Brush)Mint : White(24);
            Brush hover = primary ? new SolidColorBrush(Color.FromRgb(118, 240, 168)) : White(44);
            var b = new Border
            {
                Height = 30,
                Padding = new Thickness(14, 0, 14, 0),
                CornerRadius = new CornerRadius(15),
                Background = normal,
                Opacity = enabled ? 1.0 : 0.45,
                Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = primary ? Brushes.Black : Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (enabled)
            {
                b.MouseEnter += delegate { b.Background = hover; };
                b.MouseLeave += delegate { b.Background = normal; };
                b.MouseLeftButtonDown += (s, e) => { e.Handled = true; action(); };
            }
            return b;
        }

        private static Border DestructiveButton(string text, Action action, bool enabled)
        {
            Brush normal = new SolidColorBrush(Color.FromArgb(46, 255, 83, 75));
            Brush hover = new SolidColorBrush(Color.FromArgb(88, 255, 83, 75));
            var b = new Border
            {
                Height = 28,
                Padding = new Thickness(12, 0, 12, 0),
                CornerRadius = new CornerRadius(14),
                Background = normal,
                Opacity = enabled ? 1.0 : 0.45,
                Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(255, 120, 114)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (enabled)
            {
                b.MouseEnter += delegate { b.Background = hover; };
                b.MouseLeave += delegate { b.Background = normal; };
                b.MouseLeftButtonDown += (s, e) => { e.Handled = true; action(); };
            }
            return b;
        }

        private static Button LinkButton(string text, Action action)
        {
            var btn = new Button
            {
                Content = text,
                Foreground = Mint,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 0, 4, 0),
                Height = 30,
                Cursor = Cursors.Hand,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            var template = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(presenter);
            template.VisualTree = bd;
            btn.Template = template;
            btn.Click += delegate { action(); };
            return btn;
        }
    }
}
