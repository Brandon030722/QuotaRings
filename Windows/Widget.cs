using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static QuotaRings.Glass;

namespace QuotaRings
{
    public class Appearance
    {
        public bool Compact, Top, Follow;
        public string Bubbles, Dock;
        public bool? SnapEnabled;
        public double? Left, TopEdge;
        public string RingStyle;
        public string RingMode;
        public string ReadoutMode;
        public double? GlassOpacity;
        public int? WidgetScale;
    }

    partial class Widget : Window
    {
        readonly Canvas card = new Canvas { Background = Brushes.Transparent };
        readonly Window inspector = new Window { Width = 380, Height = 336, ShowInTaskbar = false, Title = "Quota Rings · 详情" };
        readonly Grid sheet = new Grid { Margin = new Thickness(19, 16, 19, 13) };
        readonly GlassSurface cardGlass;
        readonly GlassSurface inspectorGlass;
        readonly Profile[] slots;
        readonly Archive[] values = new Archive[4];
        readonly string[] notices = new string[4];
        readonly long[] next = new long[4];
        readonly HashSet<Profile> loading = new HashSet<Profile>();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly DispatcherTimer hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
        readonly bool demo;
        readonly Appearance options;
        readonly int[] order = { 0, 1, 2, 3 };
        int selected = -1, pressed = -1, hovering = -1;
        bool comparing, pinned, moving, popup, checkingSwitch, syncingPhone;
        long proxyStamp, nextPhoneCheck;
        string proxyModel, proxyId;
        PhoneSetupWindow phoneWindow;
        QuickMenuWindow quickMenu;
        StudioWindow studioWindow;
        System.Windows.Forms.NotifyIcon tray;
        System.Drawing.Icon trayIcon;

        internal string RingStyleCode => string.IsNullOrEmpty(options.RingStyle) ? "A" : options.RingStyle.ToUpperInvariant();
        internal string RingModeCode => string.IsNullOrEmpty(options.RingMode) ? "dual" : options.RingMode.ToLowerInvariant();
        internal string ReadoutModeCode => string.IsNullOrEmpty(options.ReadoutMode) ? "both" : options.ReadoutMode.ToLowerInvariant();
        internal double GlassOpacityValue => options.GlassOpacity.HasValue ? Math.Max(35.0, Math.Min(95.0, options.GlassOpacity.Value)) : 72.0;
        internal int WidgetScaleValue => options.WidgetScale.HasValue ? Math.Max(80, Math.Min(125, options.WidgetScale.Value)) : 100;

        readonly UpdatePanel updates;
        bool exiting, trayPending, fullscreen, initialized;
        readonly Fullscreen screenGuard = new Fullscreen();
        readonly DispatcherTimer screenTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr handle);

        public Widget(bool demo, bool updated = false)
        {
            this.demo = demo;
            if (!demo) updates = new UpdatePanel(() => fullscreen || !IsVisible || trayPending);
            prices = demo ? new RateBook() : RateBook.Load();
            Title = "Quota Rings";
            options = demo ? new Appearance() : Storage.Load("appearance", new Appearance());
            Antigravity.ShowNames = Mode == BubbleMode.Title;
            Topmost = options.Top;
            ShowActivated = false;
            if (SnapEnabled && Enum.TryParse(options.Dock,out SnapEdge saved) && Enum.IsDefined(typeof(SnapEdge),saved))
                docked = saved;
            portrait = EdgeSnap.Side(docked) ? 1 : 0;
            SetDimensions();
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (options.Left.HasValue && options.TopEdge.HasValue &&
                SystemParameters.VirtualScreenLeft <= options.Left && SystemParameters.VirtualScreenTop <= options.TopEdge &&
                options.Left + Width <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth &&
                options.TopEdge + Height <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = options.Left.Value;
                Top = options.TopEdge.Value;
            }
            cardGlass = Attach(this, card, false);
            cardGlass.SetGlassOpacity(GlassOpacityValue);
            ResizeMode = ResizeMode.CanMinimize;
            inspectorGlass = Attach(inspector, sheet, true, 20);
            inspectorGlass.SetGlassOpacity(GlassOpacityValue);
            var defaults = new[] { Profile.Builtin("codex"), Profile.Builtin("gemini"),
                Profile.Builtin("partner"), !demo && ClaudeStatus.Connected() ? Profile.Builtin("claude") : null };
            slots = demo ? defaults : Storage.Load("slots", defaults);
            if (slots == null || slots.Length != 4) throw new InvalidDataException("圆环配置损坏");
            for (int i = 0; i < 4; i++)
            {
                if (!demo && slots[i] == null && defaults[i] != null && !File.Exists(Path.Combine(Storage.Folder, "appearance.json"))
                    && !slots.Any(s => s != null && s.Icon() == defaults[i].Icon())) slots[i] = defaults[i];
                values[i] = slots[i] == null || demo ? new Archive() : Storage.Load(Storage.Key(slots[i]), new Archive());
                if (slots[i] != null) values[i].Select(slots[i].Period);
                if (values[i].Updated > 0) notices[i] = "上次读数";
            }
            Loaded += delegate {
                if (initialized) return;
                initialized = true;
                inspector.Owner = this;
                SetupDock();
                cardGlass?.UpdateBackdrop(true);
                if (!demo) {
                    InitTray();
                    CheckFullscreen();
                    screenTimer.Tick += delegate { CheckFullscreen(); };
                    screenTimer.Start();
                    Tick();
                    timer.Start();
                    updates.Start(updated);
                }
            };
            LocationChanged += delegate { Reposition(); };
            Closing += (sender,e) => {
                // Taskbar Close and Alt+F4 go through WM_CLOSE. WPF cannot hide
                // inside Closing, so cancel first and hide on the next dispatch.
                if (CanMinimizeToTray) { e.Cancel = true; RequestTray(); }
            };
            StateChanged += delegate {
                if (WindowState == WindowState.Minimized && CanMinimizeToTray) RequestTray();
            };
            Closed += delegate {
                exiting = true;
                screenTimer.Stop();
                updates?.Stop();
                timer.Stop();
                hold.Stop();
                bubbleTimer.Stop();
                quickMenu?.Close();
                studioWindow?.Close();
                phoneWindow?.Close();
                if (tray != null)
                {
                    tray.Visible = false;
                    tray.Dispose();
                    tray = null;
                }
                trayIcon?.Dispose();
                trayIcon = null;
            };
            inspector.Closing += (sender, e) => {
                if (exiting || !IsVisible || !inspector.IsVisible) return;
                e.Cancel = true;
                Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) SelectSlot(-1); }));
            };
            inspector.Deactivated += delegate {
                Dispatcher.BeginInvoke(new Action(() => {
                    if (IsVisible && !pinned && !popup && !IsActive && !inspector.IsActive && !IsMouseOver) SelectSlot(-1);
                }));
            };
            inspector.KeyDown += Escape;
            KeyDown += Escape;
            MouseRightButtonUp += (s, e) => { MenuFor(this, SlotAt(e.GetPosition(card))); };
            MouseLeftButtonDown += BeginPress;
            MouseMove += MovePress;
            MouseLeftButtonUp += EndPress;
            LostMouseCapture += delegate {
                hold.Stop();
                comparing = false;
                pressed = -1;
                if (tracking && attraction.HasValue) MoveTo(attraction.Value.Candidate,false);
                tracking = false;
                Draw();
            };
            MouseWheel += delegate(object sender, MouseWheelEventArgs e) {
                int i = SlotAt(e.GetPosition(card));
                if (i < 0 || values[i].Meters.Count < 2) return;
                var meters = values[i].Meters;
                int index = meters.FindIndex(m => m.Name == values[i].Label);
                SetPeriod(i, meters[(index + (e.Delta < 0 ? 1 : -1) + meters.Count) % meters.Count].Name);
            };
            hold.Tick += delegate { hold.Stop(); comparing = true; Draw(); };
            timer.Tick += delegate { Tick(); };
            Draw();
        }

        void Escape(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) SelectSlot(-1); }

        void SetDimensions()
        {
            Width = Vertical ? (options.Compact ? 72 : 110) : (options.Compact ? 214 : 428);
            Height = Vertical ? (options.Compact ? 282 : 428) : (options.Compact ? 102 : 128);
        }

        double Center(int column) => options.Compact ? 31.5 + column * 50.4 : 61 + 102 * column;

        int SlotAt(Point point)
        {
            if (point.X < 0 || point.X >= Width || point.Y < 0 || point.Y >= Height) return -1;
            if (Vertical) return order[(int)(point.Y*4/Height)];
            if (point.Y < 5 || point.Y > Height - 5) return -1;
            for (int i = 0; i < 4; i++)
                if (Math.Abs(Center(i) - point.X) < (options.Compact ? 24 : 45)) return order[i];
            return -1;
        }

        void BeginPress(object sender, MouseButtonEventArgs e)
        {
            FinishAnimation();
            pointerDown = Pointer();
            dragOrigin = FrameNow;
            pressed = SlotAt(e.GetPosition(card));
            reordering = pressed >= 0 && Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            moving = false;
            tracking = CaptureMouse();
            if (tracking && pressed >= 0 && !reordering) hold.Start();
        }

        void MovePress(object sender, MouseEventArgs e)
        {
            if (!tracking || e.LeftButton != MouseButtonState.Pressed) return;
            if (!moving && (Pointer()-pointerDown).Length < (comparing ? 12 : 5)) return;
            moving = true;
            hold.Stop();
            if (comparing) { comparing = false; Draw(); }
            if (!reordering) PullCard();
        }

        void EndPress(object sender, MouseButtonEventArgs e)
        {
            if (!tracking) return;
            int from = pressed, to = SlotAt(e.GetPosition(card));
            bool held = comparing;
            tracking = false;
            if (moving && !reordering) PullCard();
            ReleaseMouseCapture();
            if (moving && !reordering) {
                MoveTo(attraction.Value.Candidate,true);
                return;
            }
            if (held || from < 0 || to < 0) return;
            if (moving && to != from && reordering)
            {
                var positions = (int[])order.Clone();
                Swap(positions, Array.IndexOf(order, from), Array.IndexOf(order, to));
                var updated = positions.Select(i => slots[i]).ToArray();
                Storage.Save("slots", updated);
                Array.Copy(updated, slots, 4);
                positions.Select(i => values[i]).ToArray().CopyTo(values, 0);
                positions.Select(i => notices[i]).ToArray().CopyTo(notices, 0);
                positions.Select(i => next[i]).ToArray().CopyTo(next, 0);
                options.Follow = false;
                SaveView();
                Follow();
                SelectSlot(-1);
            }
            else if (!moving)
            {
                if (slots[to] == null) Configure(to);
                else SelectSlot(selected == to ? -1 : to);
            }
        }

        static void Swap<T>(T[] array, int a, int b)
        {
            var temp = array[a]; array[a] = array[b]; array[b] = temp;
        }

        void SaveView()
        {
            if (demo) return;
            options.Left = Left; options.TopEdge = Top;
            options.SnapEnabled = SnapEnabled;
            options.Dock = docked.ToString();
            Storage.Save("appearance", options);
            Storage.Save("slots", slots);
        }

        static TextBlock Label(string text, double size, Brush ink, bool strong = false)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = ink, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        static void Place(Canvas canvas, UIElement child, double x, double y)
        {
            Canvas.SetLeft(child, x); Canvas.SetTop(child, y);
            canvas.Children.Add(child);
        }

        static double Level(Archive value) => value.Updated == 0 ? 0 :
            value.Unit == "%" ? value.Value / 100 : value.Value > 0 ? 1 : 0;

        static string Clock(Archive value, bool small)
        {
            return ClockFor(value.ResetAt, value.Value, small);
        }

        internal static string ClockFor(long? resetAt, double value, bool small)
        {
            if (!resetAt.HasValue) return value >= 100 ? "已满" : "—";
            var t = TimeSpan.FromSeconds(Math.Max(0, resetAt.Value - Sources.Now));
            if (t.TotalSeconds == 0) return "待更新";
            if (small) return t.Days > 0 ? $"{t.Days}天{t.Hours}时" : t.Hours > 0 ? $"{t.Hours}时{t.Minutes}分" :
                t.Minutes > 0 ? $"{t.Minutes}分" : $"{t.Seconds}秒";
            return (t.Days > 0 ? $"{t.Days}天 " : "") + t.ToString(@"hh\:mm\:ss");
        }

        internal static UIElement BuildDualReadout(Meter m5, Meter mW, string ringStyle, string readoutMode, bool wide)
        {
            if (readoutMode == "low")
            {
                double low = Math.Min(m5.Value, mW.Value);
                var lbl = Label(low.ToString("0") + "%", wide ? 16 : 10.5, White(244), true);
                lbl.Effect = TextShadow();
                return lbl;
            }
            if (readoutMode == "5h")
            {
                var lbl = Label(m5.Value.ToString("0") + "%", wide ? 16 : 10.5, White(244), true);
                lbl.Effect = TextShadow();
                return lbl;
            }
            if (!wide)
            {
                var compactLbl = Label($"{m5.Value:0}/{mW.Value:0}", 10, White(242), true);
                compactLbl.Effect = TextShadow();
                return compactLbl;
            }
            bool unified = ringStyle == "B";
            Brush c5 = HealthBrush(m5.Value / 100.0);
            Brush cW = WeekBrush(mW.Value / 100.0, unified);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 5.5, Height = 5.5, Fill = c5, Margin = new Thickness(0, 1, 3, 0), VerticalAlignment = VerticalAlignment.Center });
            var n5 = Label(m5.Value.ToString("0"), 13.5, White(248), true);
            n5.Effect = TextShadow();
            row.Children.Add(n5);
            var sep = Label(" / ", 11, White(128));
            sep.Effect = TextShadow();
            row.Children.Add(sep);
            row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 5.5, Height = 5.5, Fill = cW, Margin = new Thickness(0, 1, 3, 0), VerticalAlignment = VerticalAlignment.Center });
            var nW = Label(mW.Value.ToString("0"), 12.5, White(224), true);
            nW.Effect = TextShadow();
            row.Children.Add(nW);
            return row;
        }

        internal static Grid BuildSlotDial(Profile p, Archive a, string ringStyle, string ringMode, bool wide, bool showTime, out bool isDual, out Meter m5, out Meter mW)
        {
            isDual = false;
            m5 = null;
            mW = null;
            double diameter = wide ? 60.5 : 40.5;
            bool hasDual = a != null && a.Updated > 0 && a.GetDualMeters(out m5, out mW);
            Grid dial;
            if (hasDual && ringMode == "dual")
            {
                isDual = true;
                dial = DualDial(diameter, wide ? 4.9 : 3.3, wide ? 3.7 : 2.5, wide ? 2.5 : 1.9,
                    m5.Value / 100.0, mW.Value / 100.0, ringStyle, !wide, false);
            }
            else
            {
                double level = Level(a);
                if (hasDual && ringMode == "5h") level = m5.Value / 100.0;
                else if (hasDual && ringMode == "week") level = mW.Value / 100.0;
                dial = Dial(wide ? 58.95 : 39.3, wide ? 5.85 : 3.9, level);
            }
            var icon = Mark(showTime ? "clock" : p?.Icon() ?? "add");
            double iconSize = isDual ? (wide ? 22.5 : 14.5) : (wide ? 36 : 24);
            icon.Width = icon.Height = iconSize;
            if (isDual && ringStyle == "C" && wide) icon.Margin = new Thickness(0, 0, 0, 4);
            if (p == null) icon.Opacity = 0;
            if (a.Updated == 0 && p != null) icon.Opacity = .52;
            dial.Children.Add(icon);
            return dial;
        }

        void Draw(bool includeDetails = true)
        {
            card.Children.Clear();
            string rStyle = RingStyleCode;
            string rMode = RingModeCode;
            string readMode = ReadoutModeCode;
            for (int column = 0; column < 4; column++)
            {
                int i = order[column];
                var p = slots[i];
                var a = values[i];
                bool wide = !options.Compact;
                double width = wide ? 90 : 48;
                double rowTop = EdgeSnap.Mix(5,column*Height/4,portrait);
                double center = EdgeSnap.Mix(wide ? 51.5 : 41.3,RowCenter(column),portrait) - rowTop;
                double foldAmount = Math.Sin(Math.PI*portrait);
                bool stale = notices[i] != null || a.ResetAt <= Sources.Now;
                string hint = p?.Name ?? "添加来源";
                bool showTime = comparing && a.Unit == "%" && a.Updated != 0;
                bool isDual; Meter m5, mW;
                var dial = BuildSlotDial(p, a, rStyle, rMode, wide, showTime, out isDual, out m5, out mW);
                double diameter = dial.Width;
                if (isDual)
                    hint += $" · 5小时 {m5.Value:0}% / 每周 {mW.Value:0}%";
                var hit = new Canvas { Width = width, Height = EdgeSnap.Mix(Height-10,Height/4,portrait), Background = Brushes.Transparent,
                    Cursor = Cursors.Hand, ToolTip = hint + (notices[i] == null ? "" : " · " + notices[i]) };
                dial.RenderTransformOrigin = new Point(.5, .5);
                var scale = new ScaleTransform(1, 1);
                var lift = new TranslateTransform();
                var transform = new TransformGroup();
                transform.Children.Add(scale); transform.Children.Add(lift);
                dial.RenderTransform = transform;
                var icon = dial.Children[dial.Children.Count - 1];
                Place(hit, dial, (width - diameter) / 2, center - diameter / 2);

                UIElement readoutEl;
                if (a.Updated == 0)
                {
                    readoutEl = Label("", wide ? 16.5 : 10.5, White(244), true);
                }
                else if (showTime)
                {
                    string tText = isDual
                        ? ClockFor(m5.ResetAt, m5.Value, true) + "·" + ClockFor(mW.ResetAt, mW.Value, true)
                        : Clock(a, true);
                    var num = Label(tText, wide ? 13 : 9.5, White(244), true);
                    num.Effect = TextShadow();
                    readoutEl = num;
                }
                else if (isDual)
                {
                    readoutEl = BuildDualReadout(m5, mW, rStyle, readMode, wide);
                }
                else
                {
                    string singleText = a.Display();
                    if (m5 != null && rMode == "5h") singleText = m5.Value.ToString("0") + "%";
                    else if (mW != null && rMode == "week") singleText = mW.Value.ToString("0") + "%";
                    var num = Label(singleText, wide ? 16.5 : 10.5, White(244), true);
                    num.Effect = TextShadow();
                    readoutEl = num;
                }
                var box = new Viewbox { Width = width - 2, Height = wide ? 21 : 15, Child = readoutEl,
                    StretchDirection = StretchDirection.DownOnly };
                box.Opacity = 1 - EdgeSnap.Smooth((foldAmount-.2)/.54);
                Place(hit, box, 1, center + EdgeSnap.Mix(wide ? 35 : 27,wide ? 30 : 19.5,portrait));
                if (stale) { dial.Opacity = .58; box.Opacity *= .68; }
                string shortName = p == null ? "添加来源" :
                    p.Icon() == "codex" ? "Codex" : p.Icon() == "gemini" ? "Gemini" :
                    p.Icon() == "partner" ? "Claude/GPT" : p.Icon() == "claude" ? "Claude" : p.Name;
                string periodTag = p != null && a.Updated > 0 && !isDual && !string.IsNullOrEmpty(a.Label)
                    ? " · " + (a.Label == "5 小时" ? "5h" : a.Label)
                    : "";
                var caption = Label(shortName + periodTag, 10.5, White(228));
                caption.Effect = TextShadow();
                caption.TextAlignment = TextAlignment.Center; caption.Width = width;
                if (wide && portrait == 0) Place(hit, caption, 0, 100);
                Action<bool, int> animate = (over, milliseconds) => {
                    var duration = TimeSpan.FromMilliseconds(milliseconds);
                    var zoom = new DoubleAnimation((over ? 1.065 : 1) - .16*foldAmount, duration);
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, zoom);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);
                    lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(over ? -3 : 0, duration));
                    caption.Opacity = over ? 1 : 0;
                    if (p == null) icon.Opacity = over ? 1 : 0;
                };
                animate(comparing || selected == i || hovering == i, 0);
                hit.MouseEnter += delegate { hovering = i; animate(true, 130); };
                hit.MouseLeave += delegate { if (hovering == i) hovering = -1; animate(comparing || selected == i, 130); };
                Place(card, hit, EdgeSnap.Mix(Center(column),Width/2,portrait) - width / 2, rowTop);
            }
            if (!demo) UpdateTrayTooltip();
            if (includeDetails) DrawDetails();
            studioWindow?.SyncFromWidget();
        }

        void InitTray()
        {
            if (tray != null) return;
            try { trayIcon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); }
            catch (Exception) { }
            tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = trayIcon ?? System.Drawing.SystemIcons.Application,
                Text = "Quota Rings",
                Visible = true
            };
            tray.MouseUp += (s, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left)
                {
                    Dispatcher.BeginInvoke(new Action(RevealWidget));
                }
                else if (e.Button == System.Windows.Forms.MouseButtons.Right)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var handle = new WindowInteropHelper(this).Handle;
                        if (handle != IntPtr.Zero) SetForegroundWindow(handle);
                        MenuFor(null);
                    }));
                }
            };
            UpdateTrayTooltip();
        }

        void UpdateTrayTooltip()
        {
            if (tray == null) return;
            var parts = new List<string>();
            for (int n = 0; n < 4; n++)
            {
                int i = order[n];
                if (slots[i] != null && values[i].Updated > 0) parts.Add(values[i].Display());
            }
            string summary = parts.Count > 0 ? "Quota Rings · " + string.Join(" / ", parts) : "Quota Rings";
            if (summary.Length > 63) summary = summary.Substring(0, 62) + "…";
            tray.Text = summary;
        }

        bool CanMinimizeToTray => !exiting && tray?.Visible == true && !Dispatcher.HasShutdownStarted;

        void RequestTray()
        {
            if (trayPending) return;
            trayPending = true;
            Dispatcher.BeginInvoke(new Action(() => {
                if (trayPending && CanMinimizeToTray) HideToTray();
                trayPending = false;
            }));
        }

        void HideToTray()
        {
            if (!IsVisible) return;
            FinishAnimation();
            ClearBubbles();
            SelectSlot(-1);
            film?.Hide();
            Hide();
            screenTimer.Stop();
        }

        internal void RevealWidget()
        {
            if (exiting || Dispatcher.HasShutdownStarted) return;
            trayPending = false;
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (!IsVisible) Show();
            if (!demo) {
                screenTimer.Start();
                CheckFullscreen();
            }
            ApplyDesktopLevel();
            if (!fullscreen) updates?.ResumeOffer();
            if (!fullscreen && Topmost) Activate();
            cardGlass?.UpdateBackdrop();
            Draw();
        }

        void ToggleWidgetVisibility()
        {
            if (IsVisible) HideToTray();
            else RevealWidget();
        }

        internal void ExitWidget()
        {
            exiting = true;
            Application.Current.Shutdown();
        }

        void CheckFullscreen()
        {
            if (!IsVisible || exiting || tracking || WindowState == WindowState.Minimized) return;
            SetFullscreen(screenGuard.Over(new WindowInteropHelper(this).Handle));
            CheckActiveBubble();
        }

        void SetFullscreen(bool covered)
        {
            if (fullscreen == covered) return;
            fullscreen = covered;
            if (covered) {
                ClearBubbles();
                film?.Hide();
                if (inspector.IsVisible) {
                    if (pinned) inspector.Hide();
                    else SelectSlot(-1);
                }
            }
            ApplyPriority();
            if (!covered) updates?.ResumeOffer();
            if (!covered && pinned && selected >= 0 && IsVisible) {
                Reposition();
                inspector.ShowActivated = false;
                inspector.Show();
                inspector.ShowActivated = true;
            }
        }

        // The saved choice must survive entering fullscreen and any settings changes.
        void ApplyPriority()
        {
            Topmost = options.Top && !fullscreen;
            inspector.Topmost = (pinned || options.Top) && !fullscreen;
            ApplyDesktopLevel();
        }

        Rect WorkArea(bool atPointer = false)
        {
            var area = SystemParameters.WorkArea;
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
            {
                var screen = atPointer ? System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position)
                                       : System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle);
                var work = screen.WorkingArea;
                var scale = source.CompositionTarget.TransformFromDevice;
                area = new Rect(scale.Transform(new Point(work.Left, work.Top)), scale.Transform(new Point(work.Right, work.Bottom)));
            }
            return area;
        }

        void Reposition()
        {
            if (!IsLoaded) return;
            if (selected < 0) { PositionBubble(); return; }
            var area = WorkArea();
            if (Vertical) {
                double sideX = FrameNow.MidX < area.Left+area.Width/2 ? Left+Width+10 : Left-inspector.Width-10;
                inspector.Left = Math.Max(area.Left+10,Math.Min(sideX,area.Right-inspector.Width-10));
                double y = Top+RowCenter(Array.IndexOf(order,selected))-inspector.Height/2;
                inspector.Top = Math.Max(area.Top+10,Math.Min(y,area.Bottom-inspector.Height-10));
                inspectorGlass?.UpdateBackdrop();
                PositionBubble();
                return;
            }
            var x = Left + Center(Array.IndexOf(order, selected)) - inspector.Width / 2;
            inspector.Left = Math.Max(area.Left + 10, Math.Min(x, area.Right - inspector.Width - 10));
            inspector.Top = Top + Height + 10 + inspector.Height < area.Bottom ?
                Top + Height + 10 : Math.Max(area.Top, Top - 10 - inspector.Height);
            inspectorGlass?.UpdateBackdrop();
            PositionBubble();
        }

        void SelectSlot(int index)
        {
            selected = index;
            page = "summary"; date = null; used = absolute = false;
            if (selected < 0) { inspector.Hide(); pinned = false; }
            Draw();
            if (selected >= 0 && IsLoaded && IsVisible && !fullscreen)
            {
                Reposition();
                inspector.Topmost = pinned || Topmost;
                inspector.Show();
                inspector.Activate();
                inspectorGlass?.UpdateBackdrop();
            }
            PositionBubble();
        }

        void SetPeriod(int index, string name)
        {
            slots[index].Period = name;
            values[index].Select(name);
            SaveView(); Draw();
        }

        ContextMenu BuildMenu(Window owner)
        {
            var menu = new ContextMenu();
            MenuItem Item(string name, Action action, bool check = false)
            {
                var item = new MenuItem { Header = name, IsChecked = check };
                item.Click += delegate { action(); };
                return item;
            }
            var receipt = Item("今日 AI 账单…", OpenReceipt);
            receipt.IsEnabled = !openingReceipt;
            menu.Items.Add(receipt);
            menu.Items.Add(Item("立即刷新", () => { Array.Clear(next, 0, 4); Tick(); }));
            var sources = new MenuItem { Header = "来源与额度" };
            if (proxyModel != null && Sources.Now - proxyStamp < 300)
                sources.Items.Add(new MenuItem { Header = "CC Switch · " + proxyModel, IsEnabled = false });
            if (owner == inspector && selected >= 0)
            {
                int index = selected;
                sources.Items.Add(Item("更换此环…", () => Configure(index)));
                if (values[index].Meters.Count > 1)
                    sources.Items.Add(Item("自动显示较低额度", () => SetPeriod(index, null), slots[index].Period == null));
            }
            else for (int n = 0; n < 4; n++)
            {
                int i = order[n];
                string label = slots[i] == null ? "添加来源" : slots[i].Name + "   " + values[i].Display();
                sources.Items.Add(Item($"第 {n + 1} 环 · {label}…", () => Configure(i)));
            }
            sources.Items.Add(new Separator());
            sources.Items.Add(Item(!demo && ClaudeStatus.Connected() ? "断开 Claude Code 状态栏…" : "连接 Claude Code 状态栏…", ConnectClaude));
            menu.Items.Add(sources);
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(!demo && PhoneRelay.IsConnected() ? "手机同步 · 已连接…" : "连接手机同步…", OpenPhoneSync));
            menu.Items.Add(BubbleMenu());
            var display = new MenuItem { Header = "桌面显示" };
            display.Items.Add(Item("保持置顶", () => { options.Top = !options.Top; ApplyPriority(); SaveView(); }, options.Top));
            display.Items.Add(Item("靠近屏幕边缘自动吸附", ToggleSnap, SnapEnabled));
            display.Items.Add(EdgeMenu());
            display.Items.Add(Item("加宽四环", () => { FinishAnimation(); options.Compact = !options.Compact; MoveTo(docked,false); }, !options.Compact));
            menu.Items.Add(display);
            var preferences = new MenuItem { Header = "偏好设置" };
            preferences.Items.Add(Item("最近使用的模型排在首位", () => { options.Follow = !options.Follow; SaveView(); Follow(); Draw(); }, options.Follow));
            preferences.Items.Add(StartupMenuItem());
            menu.Items.Add(preferences);
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(IsVisible ? "收起悬浮窗（常驻托盘）" : "显示悬浮窗", ToggleWidgetVisibility));
            menu.Items.Add(Item("检查更新…", () => updates?.Check(true)));
            menu.Items.Add(Item("退出 Quota Rings", ExitWidget));
            FluentTheme.StyleContextMenu(menu);
            return menu;
        }

        void MenuFor(Window owner, int contextSlot = -1)
        {
            if (quickMenu != null)
            {
                try { quickMenu.Close(); } catch (Exception) { }
                quickMenu = null;
            }
            int targetSlot = owner == inspector && selected >= 0 ? selected : contextSlot;
            popup = true;
            quickMenu = new QuickMenuWindow(this, targetSlot);
            quickMenu.Closed += delegate { quickMenu = null; popup = false; };
            quickMenu.ShowAtCursor();
        }

        internal void OpenStudio(int initialTab = 0)
        {
            if (studioWindow != null)
            {
                studioWindow.SelectTab(initialTab);
                if (studioWindow.WindowState == WindowState.Minimized) studioWindow.WindowState = WindowState.Normal;
                studioWindow.SyncFromWidget();
                studioWindow.Activate();
                studioWindow.Focus();
                return;
            }
            studioWindow = new StudioWindow(this, initialTab);
            studioWindow.Closed += delegate { studioWindow = null; };
            studioWindow.Show();
            studioWindow.Activate();
        }

        // StudioWindow / QuickMenuWindow 统一状态读写接口
        internal Profile[] SlotsSnapshot => slots;
        internal Archive[] ValuesSnapshot => values;
        internal string[] NoticesSnapshot => notices;
        internal int[] OrderSnapshot => order;
        internal RateBook PricesBook => prices;
        internal Appearance AppearanceOptions => options;
        internal SnapEdge CurrentDock => docked;
        internal bool IsCompactMode => options.Compact;
        internal bool IsTopmostMode => options.Top;
        internal bool IsFollowMode => options.Follow;
        internal bool IsSnapMode => SnapEnabled;
        internal bool IsVerticalMode => Vertical;
        internal bool IsDemoMode => demo;
        internal bool IsOpeningReceipt => openingReceipt;
        internal BubbleMode CurrentBubbleMode => Mode;

        internal void SetRingStyle(string styleCode)
        {
            options.RingStyle = styleCode;
            SaveView();
            Draw();
        }

        internal void SetRingMode(string modeCode)
        {
            options.RingMode = modeCode;
            SaveView();
            Draw();
        }

        internal void SetReadoutMode(string modeCode)
        {
            options.ReadoutMode = modeCode;
            SaveView();
            Draw();
        }

        internal void SetGlassOpacity(double percent)
        {
            options.GlassOpacity = Math.Max(35.0, Math.Min(95.0, Math.Round(percent)));
            cardGlass?.SetGlassOpacity(GlassOpacityValue);
            inspectorGlass?.SetGlassOpacity(GlassOpacityValue);
            SaveView();
            studioWindow?.SyncFromWidget();
        }

        internal void SetCompactMode(bool compact)
        {
            if (options.Compact == compact) return;
            FinishAnimation();
            options.Compact = compact;
            MoveTo(docked, false);
            SaveView();
            Draw();
        }

        internal void SetTopmostMode(bool top)
        {
            options.Top = top;
            ApplyPriority();
            SaveView();
            studioWindow?.SyncFromWidget();
        }

        internal void SetFollowMode(bool follow)
        {
            options.Follow = follow;
            SaveView();
            Follow();
            Draw();
        }

        internal void ToggleSnapMode()
        {
            ToggleSnap();
            SaveView();
            studioWindow?.SyncFromWidget();
        }

        internal void SetDockEdge(SnapEdge edge, bool animate = true)
        {
            FinishAnimation();
            if (edge != SnapEdge.None) options.SnapEnabled = true;
            MoveTo(edge, animate);
            SaveView();
            studioWindow?.SyncFromWidget();
        }

        internal void SetBubbleModeSetting(BubbleMode mode)
        {
            ClearBubbles();
            options.Bubbles = mode.ToString().ToLowerInvariant();
            Antigravity.ShowNames = mode == BubbleMode.Title;
            SaveView();
            studioWindow?.SyncFromWidget();
        }

        internal void PreviewBubbleAction()
        {
            if (Mode == BubbleMode.Off) return;
            int index = selected >= 0 ? selected : order[0];
            string source = slots[index]?.Icon() ?? "codex";
            Enqueue(new TurnDone(source, values[index].Model ?? slots[index]?.Name ?? "Codex",
                "示例 · 整理今日用量", DateTimeOffset.Now, Guid.NewGuid().ToString()));
        }

        internal void RefreshAllNow()
        {
            Array.Clear(next, 0, 4);
            Tick();
        }

        internal void OpenReceiptAction() => OpenReceipt();
        internal void OpenPhoneSyncAction() => OpenPhoneSync();
        internal void ConnectClaudeAction() { ConnectClaude(); studioWindow?.SyncFromWidget(); }
        internal void ConfigureSlotAction(int slotIndex) { Configure(slotIndex); studioWindow?.SyncFromWidget(); }
        internal void ToggleVisibilityAction() { ToggleWidgetVisibility(); studioWindow?.SyncFromWidget(); }
        internal void CheckUpdatesAction() => updates?.Check(true);

        internal void MoveSlotToFirst(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= 4 || slotIndex == 0) return;
            var positions = (int[])order.Clone();
            int pos = Array.IndexOf(positions, slotIndex);
            if (pos <= 0) return;
            Swap(positions, 0, pos);
            var updated = positions.Select(idx => slots[idx]).ToArray();
            if (!demo) Storage.Save("slots", updated);
            Array.Copy(updated, slots, 4);
            positions.Select(idx => values[idx]).ToArray().CopyTo(values, 0);
            positions.Select(idx => notices[idx]).ToArray().CopyTo(notices, 0);
            positions.Select(idx => next[idx]).ToArray().CopyTo(next, 0);
            options.Follow = false;
            SaveView();
            Follow();
            Draw();
        }

        internal void ClearSlotAction(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= 4 || slots[slotIndex] == null) return;
            if (MessageBox.Show($"断开「{slots[slotIndex].Name}」并保留历史记录？", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            var revised = (Profile[])slots.Clone();
            revised[slotIndex] = null;
            if (!demo) Storage.Save("slots", revised);
            slots[slotIndex] = null;
            values[slotIndex] = new Archive();
            notices[slotIndex] = null;
            next[slotIndex] = 0;
            if (selected == slotIndex) SelectSlot(-1);
            Draw();
        }

        internal string GetTodayCostSummary()
        {
            double usd = 0, cny = 0;
            bool any = false;
            for (int i = 0; i < 4; i++)
            {
                if (slots[i] == null) continue;
                var period = new SpendPeriod(values[i], prices, 1);
                if (!period.HasRecords) continue;
                any = true;
                foreach (var m in period.Models)
                {
                    foreach (var amt in m.Spend.Amounts())
                    {
                        if (amt.Currency == "CNY") cny += amt.Value;
                        else usd += amt.Value;
                    }
                }
            }
            if (!any) return "今日小票";
            if (usd > 0 && cny > 0) return $"${usd:0.00} + ¥{cny:0.00}";
            if (cny > 0) return $"¥{cny:0.00}";
            if (usd > 0) return $"${usd:0.00}";
            return "今日小票";
        }

        internal bool TryGetStartupState(out bool enabled)
        {
            enabled = false;
            if (demo) return false;
            try
            {
                enabled = Program.StartupEnabled(Program.StartupFile());
                return true;
            }
            catch { return false; }
        }

        internal bool TrySetStartupState(bool enabled, out string errorMessage)
        {
            errorMessage = null;
            if (demo) { errorMessage = "演示模式不可更改自启"; return false; }
            try
            {
                Program.SetStartup(Program.StartupFile(), enabled);
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        internal void EditModelRateAction(string model)
        {
            if (string.IsNullOrWhiteSpace(model)) return;
            EditRate(model);
            studioWindow?.SyncFromWidget();
        }

        const string BillingWriteFailure = "花费保存失败", ArchiveFailure = "无法读写本地数据";
        bool openingReceipt;
        async void OpenReceipt()
        {
            if (openingReceipt) return;
            openingReceipt = true;
            try
            {
                string json = ReceiptLedger.Snapshot(slots, values, prices, DateTimeOffset.Now,
                    key => demo ? new Archive() : Storage.Load(key, new Archive()),
                    notices.Any(note => note == BillingWriteFailure || note == ArchiveFailure));
                bool shown = await Task.Run(() => {
                    using (var file = Assembly.GetExecutingAssembly().GetManifestResourceStream("Receipt.html"))
                    using (var reader = new StreamReader(file))
                    {
                        string html = ReceiptPreview.Render(reader.ReadToEnd(), json);
                        return ReceiptPreview.Show(html, url => Dispatcher.Invoke(() => {
                            using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
                        }), TimeSpan.FromSeconds(45));
                    }
                });
                if (!shown && !exiting) MessageBox.Show("浏览器未在时限内打开本地小票，请重新选择「今日 AI 账单」。", Title);
            }
            catch
            {
                if (!exiting) MessageBox.Show("无法打开今日 AI 账单。请检查本地记录、默认浏览器和本机回环访问权限。", Title);
            }
            finally { openingReceipt = false; }
        }

        internal SyncSnapshot BuildPhoneSnapshot()
        {
            return SyncSnapshot.FromDesktop(slots, values, order);
        }

        void OpenPhoneSync()
        {
            if (phoneWindow != null)
            {
                if (phoneWindow.WindowState == WindowState.Minimized) phoneWindow.WindowState = WindowState.Normal;
                phoneWindow.Activate();
                phoneWindow.Focus();
                return;
            }
            phoneWindow = new PhoneSetupWindow(BuildPhoneSnapshot);
            phoneWindow.Closed += delegate { phoneWindow = null; Draw(); };
            phoneWindow.Show();
            phoneWindow.Activate();
        }

        async void TriggerAutoPhoneSync()
        {
            syncingPhone = true;
            try
            {
                SyncSnapshot snapshot = BuildPhoneSnapshot();
                bool sent = await PhoneRelay.SendAsync(snapshot, automatic: true);
                if (sent && phoneWindow != null) phoneWindow.RefreshFromExternal();
            }
            catch (SyncError ex)
            {
                if (ex.Code != SyncErrorCode.NoReading && phoneWindow != null) phoneWindow.RefreshFromExternal();
            }
            catch (Exception) { }
            finally { syncingPhone = false; }
        }

        MenuItem StartupMenuItem()
        {
            var item = new MenuItem { Header = "开机自启动", IsCheckable = true };
            if (demo) { item.IsEnabled = false; return item; }
            const string error = "请检查当前用户启动文件夹的访问权限和同名快捷方式。";
            try
            {
                string path = Program.StartupFile();
                item.IsChecked = Program.StartupEnabled(path);
                item.Click += delegate {
                    try { Program.SetStartup(path, item.IsChecked); }
                    catch
                    {
                        item.IsChecked = !item.IsChecked;
                        MessageBox.Show("无法更改开机自启动。" + error, Title);
                    }
                };
            }
            catch
            {
                item.IsCheckable = false;
                item.Click += delegate { MessageBox.Show("无法读取开机自启动状态。" + error, Title); };
            }
            return item;
        }

        void ConnectClaude()
        {
            bool enable = !ClaudeStatus.Connected();
            string text = enable ? "在 Claude Code 的个人设置中注册额度状态栏？连接后请重新启动 Claude Code。" :
                "移除 Quota Rings 注册的状态栏命令？";
            if (MessageBox.Show(text, Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try
            {
                ClaudeStatus.Configure(enable);
                int i = Array.FindIndex(slots, p => p?.Icon() == "claude");
                if (i < 0 && enable)
                {
                    i = Array.FindLastIndex(slots, p => p == null);
                    if (i >= 0) { slots[i] = Profile.Builtin("claude"); SaveView(); }
                }
                if (i >= 0) { next[i] = 0; Tick(); }
            }
            catch (InvalidDataException e) { MessageBox.Show(e.Message); }
            catch { MessageBox.Show("无法更新 Claude Code 设置，请检查权限和 JSON 格式。"); }
        }

        void Configure(int i)
        {
            SelectSlot(-1);
            var ownerWin = studioWindow != null && studioWindow.IsVisible ? (Window)studioWindow : this;
            var form = new ProfileForm(slots[i]) { Owner = ownerWin };
            if (form.ShowDialog() != true) return;
            var updated = form.Result;
            try
            {
                if (updated != null && slots.Where((entry, slot) => slot != i && entry != null)
                    .Any(entry => Storage.Key(entry) == Storage.Key(updated)))
                {
                    MessageBox.Show("该来源已在另一个圆环显示。");
                    return;
                }
                var archive = updated == null ? new Archive() : Storage.Load(Storage.Key(updated), new Archive());
                var revised = (Profile[])slots.Clone();
                revised[i] = updated;
                Storage.Save("slots", revised);
                slots[i] = updated;
                values[i] = archive;
                notices[i] = null;
                next[i] = 0;
                if (updated?.Icon() == "claude" && !ClaudeStatus.Connected()) ConnectClaude();
                SelectSlot(updated == null ? -1 : i);
                Tick();
            }
            catch { MessageBox.Show("无法保存配置，请检查本地存储。"); }
        }

        void Follow()
        {
            for (int n = 0; n < 4; n++) order[n] = n;
            if (options.Follow)
            {
                int recent = order.OrderByDescending(n => values[n].Activity).First();
                if (values[recent].Activity > 0) Swap(order, 0, recent);
            }
            Reposition();
        }

        async void PollSwitch()
        {
            checkingSwitch = true;
            try
            {
                var row = await Task.Run(() => SwitchDb.Recent());
                if (row == null || !Sources.ValidModel(row[1]) || !long.TryParse(row[2], out var stamp)
                    || stamp <= proxyStamp || Sources.Now - stamp > 300) return;
                proxyId = row[0]; proxyModel = row[1]; proxyStamp = stamp;
                for (int i = 0; i < 4; i++)
                    if (slots[i]?.SwitchId == row[0] && Sources.Now - values[i].Updated >= 10) next[i] = 0;
            }
            finally { checkingSwitch = false; }
        }

        void Tick()
        {
            if (!scanning && Sources.Now >= nextScan) { nextScan = Sources.Now + 2; ScanConversations(); }
            while (Antigravity.Pending.TryDequeue(out var item)) ApplyConversations(item);
            if (!checkingSwitch && Sources.Now % 3 == 0) PollSwitch();
            if (!demo && !syncingPhone && PhoneRelay.IsConnected() && Sources.Now >= nextPhoneCheck)
            {
                nextPhoneCheck = Sources.Now + 30;
                TriggerAutoPhoneSync();
            }
            for (int i = 0; i < 4; i++)
                if (slots[i] != null && Sources.Now >= next[i]) Refresh(i);
            if (comparing) Draw();
            UpdateSummaryCountdowns();
        }

        async void Refresh(int index)
        {
            var profile = slots[index];
            if (profile == null || !loading.Add(profile)) return;
            var key = Storage.Key(profile);
            bool redraw = true;
            try
            {
                var sample = await Sources.Fetch(profile);
                if (slots[index] != profile) return;
                if (Storage.Key(profile) != key)
                {
                    values[index] = Storage.Load(Storage.Key(profile), new Archive());
                    SaveView();
                }
                var history = values[index];
                foreach (var turn in completions.Take(sample.CompletedTurns)) Enqueue(turn);
                sample.CompletedTurns.Clear();
                if (profile.SwitchId != null && proxyStamp > sample.Activity && profile.SwitchId == proxyId)
                {
                    sample.Model = proxyModel;
                    sample.Activity = proxyStamp;
                }
                bool changed = sample.Updated != history.Updated || notices[index] != null;
                if (!changed && profile.Local && history.ResetAt > Sources.Now)
                {
                    next[index] = Sources.Now + 2;
                    redraw = false;
                    return;
                }
                history.Apply(sample);
                history.Select(profile.Period);
                if (changed) Storage.Save(Storage.Key(profile), history);
                notices[index] = null;
                int interval = profile.Icon() == "claude" || profile.Icon() == "codex" ? 2 :
                    profile.Local ? (Sources.Now - sample.Activity < 90 ? 4 : 15) : Sources.Now - sample.Activity < 120 ? 10 : 45;
                next[index] = Sources.Now + interval;
            }
            catch (Exception e)
            {
                if (slots[index] != profile) return;
                string problem = e is InvalidDataException ? e.Message :
                    e is IOException || e is UnauthorizedAccessException ? ArchiveFailure : "连接失败，请检查配置";
                redraw = notices[index] != problem;
                notices[index] = problem;
                next[index] = Sources.Now + (profile.Local ? 8 : 120);
            }
            finally
            {
                loading.Remove(profile);
                if (redraw && pressed < 0) { Follow(); Draw(); }
            }
        }
    }
}
