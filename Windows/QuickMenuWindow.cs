using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using static QuotaRings.Glass;
using Screen = System.Windows.Forms.Screen;

namespace QuotaRings
{
    // 深色液态玻璃扁平右键快捷浮层（零多级嵌套，低频配置收口至 Studio 控制台）
    internal sealed class QuickMenuWindow : Window
    {
        private readonly Widget widget;
        private readonly int targetSlot;
        private readonly StackPanel body = new StackPanel { Margin = new Thickness(11, 11, 11, 11) };
        private readonly GlassSurface surface;
        private bool closing;

        private static readonly Brush PillBg = CreateBrush(24, 255, 255, 255);
        private static readonly Brush PillHoverBg = CreateBrush(44, 255, 255, 255);
        private static readonly Brush PillBorder = CreateBrush(40, 255, 255, 255);
        private static readonly Brush ActiveFill = CreateBrush(52, 90, 232, 148);
        private static readonly Brush ActiveHoverFill = CreateBrush(74, 90, 232, 148);
        private static readonly Brush ActiveBorder = CreateBrush(142, 90, 232, 148);
        private static readonly Brush ActiveText = CreateBrush(255, 162, 247, 198);
        private static readonly Brush SegTrackBg = CreateBrush(20, 255, 255, 255);
        private static readonly Brush SegActiveBg = CreateBrush(44, 255, 255, 255);
        private static readonly Brush DangerBg = CreateBrush(42, 255, 91, 82);
        private static readonly Brush DangerHoverBg = CreateBrush(68, 255, 91, 82);
        private static readonly Brush DangerBorder = CreateBrush(110, 255, 91, 82);
        private static readonly Brush DangerText = CreateBrush(255, 255, 158, 152);
        private static readonly Brush RowHoverBg = CreateBrush(28, 255, 255, 255);

        private static Brush CreateBrush(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        public QuickMenuWindow(Widget widget, int targetSlot)
        {
            this.widget = widget;
            this.targetSlot = targetSlot;

            Title = "Quota Rings · 快捷操作";
            Width = 256;
            SizeToContent = SizeToContent.Height;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;

            surface = Attach(this, body, true, 16);
            surface.SetGlassOpacity(widget.GlassOpacityValue);

            KeyDown += (s, e) => { if (e.Key == Key.Escape) SafeClose(); };
            Deactivated += delegate { SafeClose(); };

            BuildContent();
        }

        public void ShowAtCursor()
        {
            var pt = System.Windows.Forms.Cursor.Position;
            var screen = Screen.FromPoint(pt);
            var work = screen.WorkingArea;

            Show();
            UpdateLayout();

            double scaleX = 1.0, scaleY = 1.0;
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                scaleX = src.CompositionTarget.TransformToDevice.M11;
                scaleY = src.CompositionTarget.TransformToDevice.M22;
            }
            double cx = pt.X / scaleX;
            double cy = pt.Y / scaleY;
            double leftBound = work.Left / scaleX + 8;
            double topBound = work.Top / scaleY + 8;
            double rightBound = work.Right / scaleX - 8;
            double bottomBound = work.Bottom / scaleY - 8;

            double w = ActualWidth > 0 ? ActualWidth : Width;
            double h = ActualHeight > 0 ? ActualHeight : 290;

            Left = Math.Max(leftBound, Math.Min(cx + 4, rightBound - w));
            Top = cy + h + 8 <= bottomBound ? cy + 4 : Math.Max(topBound, cy - h - 4);
            surface.UpdateBackdrop(true);
            Activate();
        }

        private void SafeClose()
        {
            if (closing) return;
            closing = true;
            try { Close(); } catch (Exception) { }
        }

        private void RunAndClose(Action action)
        {
            SafeClose();
            Dispatcher.BeginInvoke(action);
        }

        private void BuildContent()
        {
            body.Children.Clear();

            // 1. 顶部四颗高频胶囊（置顶 / 紧凑 / 吸附 / 刷新）
            var quickRow = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 8) };
            quickRow.Children.Add(QuickPill("置顶", widget.IsTopmostMode, () => {
                widget.SetTopmostMode(!widget.IsTopmostMode);
                BuildContent();
            }, new Thickness(0, 0, 5, 0)));
            quickRow.Children.Add(QuickPill("紧凑", widget.IsCompactMode, () => {
                widget.SetCompactMode(!widget.IsCompactMode);
                BuildContent();
            }, new Thickness(0, 0, 5, 0)));
            quickRow.Children.Add(QuickPill("吸附", widget.IsSnapMode, () => {
                widget.ToggleSnapMode();
                BuildContent();
            }, new Thickness(0, 0, 5, 0)));
            quickRow.Children.Add(QuickPill("刷新", false, () => RunAndClose(widget.RefreshAllNow), new Thickness(0)));
            body.Children.Add(quickRow);

            // 2. 行内分段切换：内外双环 / 仅 5h / 仅每周
            var segBorder = new Border
            {
                Background = SegTrackBg,
                BorderBrush = PillBorder,
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 9)
            };
            var segGrid = new UniformGrid { Columns = 3 };
            string curMode = widget.RingModeCode;
            segGrid.Children.Add(SegItem("内外双环", curMode == "dual", () => { widget.SetRingMode("dual"); BuildContent(); }));
            segGrid.Children.Add(SegItem("仅 5h", curMode == "5h", () => { widget.SetRingMode("5h"); BuildContent(); }));
            segGrid.Children.Add(SegItem("仅每周", curMode == "week", () => { widget.SetRingMode("week"); BuildContent(); }));
            segBorder.Child = segGrid;
            body.Children.Add(segBorder);

            body.Children.Add(Divider());

            // 3. 高亮主入口：打开 Studio 控制台
            body.Children.Add(PrimaryConsoleRow());

            // 4. 扁平高频操作列表
            string costText = widget.GetTodayCostSummary();
            body.Children.Add(ActionRow("今日 AI 账单", costText, true, !widget.IsOpeningReceipt, () => RunAndClose(widget.OpenReceiptAction)));

            if (targetSlot >= 0 && targetSlot < 4)
            {
                string slotName = widget.SlotsSnapshot[targetSlot]?.Name;
                string label = string.IsNullOrEmpty(slotName) ? $"配置第 {targetSlot + 1} 环来源…" : $"更换此环来源…";
                int slotCapture = targetSlot;
                body.Children.Add(ActionRow(label, "›", false, true, () => RunAndClose(() => widget.ConfigureSlotAction(slotCapture))));
            }
            else
            {
                body.Children.Add(ActionRow("管理 4 个来源槽位…", "›", false, true, () => RunAndClose(() => widget.OpenStudio(1))));
            }

            bool phoneOk = !widget.IsDemoMode && PhoneRelay.IsConnected();
            body.Children.Add(ActionRow("手机端加密同步", phoneOk ? "已连接" : "未连接", phoneOk, true, () => RunAndClose(widget.OpenPhoneSyncAction)));

            body.Children.Add(Divider());

            // 5. 底部双按钮（收起到托盘 / 退出软件）
            var bottomRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 0) };
            bottomRow.Children.Add(FooterPill(widget.IsVisible ? "收起到托盘" : "显示悬浮窗", false, () => RunAndClose(widget.ToggleVisibilityAction), new Thickness(0, 0, 6, 0)));
            bottomRow.Children.Add(FooterPill("退出软件", true, () => RunAndClose(widget.ExitWidget), new Thickness(0)));
            body.Children.Add(bottomRow);
        }

        private static Border Divider()
        {
            return new Border
            {
                Height = 1,
                Background = White(32),
                Margin = new Thickness(2, 1, 2, 8)
            };
        }

        private Border QuickPill(string label, bool active, Action onClick, Thickness margin)
        {
            Brush normalBg = active ? ActiveFill : PillBg;
            Brush hoverBg = active ? ActiveHoverFill : PillHoverBg;
            var border = new Border
            {
                Height = 30,
                Margin = margin,
                CornerRadius = new CornerRadius(8),
                Background = normalBg,
                BorderBrush = active ? ActiveBorder : PillBorder,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = label,
                    FontSize = 12,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = active ? ActiveText : Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            border.MouseEnter += delegate { border.Background = hoverBg; };
            border.MouseLeave += delegate { border.Background = normalBg; };
            border.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return border;
        }

        private Border SegItem(string label, bool active, Action onClick)
        {
            Brush normalBg = active ? SegActiveBg : Brushes.Transparent;
            var border = new Border
            {
                Height = 25,
                CornerRadius = new CornerRadius(6.5),
                Background = normalBg,
                BorderBrush = active ? White(42) : Brushes.Transparent,
                BorderThickness = new Thickness(active ? 0.75 : 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = label,
                    FontSize = 11.5,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = active ? Mint : White(192),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            border.MouseEnter += delegate { if (!active) border.Background = White(18); };
            border.MouseLeave += delegate { border.Background = normalBg; };
            border.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return border;
        }

        private Border PrimaryConsoleRow()
        {
            var dock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            var chev = GlyphIcon("chevron", 11, ActiveText, 1.7);
            DockPanel.SetDock(chev, Dock.Right);
            dock.Children.Add(chev);

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var gear = GlyphIcon("settings", 13, ActiveText, 1.55);
            gear.Margin = new Thickness(0, 0, 7, 0);
            left.Children.Add(gear);
            left.Children.Add(new TextBlock
            {
                Text = "打开 Studio 控制台…",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ActiveText,
                VerticalAlignment = VerticalAlignment.Center
            });
            dock.Children.Add(left);

            var border = new Border
            {
                Height = 36,
                CornerRadius = new CornerRadius(9),
                Background = ActiveFill,
                BorderBrush = ActiveBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
                Child = dock
            };
            border.MouseEnter += delegate { border.Background = ActiveHoverFill; };
            border.MouseLeave += delegate { border.Background = ActiveFill; };
            border.MouseLeftButtonUp += (s, e) => { e.Handled = true; RunAndClose(() => widget.OpenStudio(0)); };
            return border;
        }

        private Border ActionRow(string title, string rightTag, bool accentTag, bool enabled, Action onClick)
        {
            var dock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(rightTag))
            {
                UIElement badge;
                if (rightTag == "›")
                {
                    badge = GlyphIcon("chevron", 10, White(148), 1.55);
                }
                else
                {
                    badge = new Border
                    {
                        Background = accentTag ? CreateBrush(34, 90, 232, 148) : White(18),
                        BorderBrush = accentTag ? CreateBrush(88, 90, 232, 148) : White(28),
                        BorderThickness = new Thickness(0.75),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(6, 2, 6, 2),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = rightTag,
                            FontSize = 11,
                            FontWeight = accentTag ? FontWeights.SemiBold : FontWeights.Normal,
                            Foreground = accentTag ? Mint : White(166)
                        }
                    };
                }
                DockPanel.SetDock(badge, Dock.Right);
                dock.Children.Add(badge);
            }

            dock.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                Foreground = enabled ? White(242) : White(120),
                VerticalAlignment = VerticalAlignment.Center
            });

            var row = new Border
            {
                Height = 32,
                CornerRadius = new CornerRadius(7),
                Background = Brushes.Transparent,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 1, 0, 2),
                Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
                IsEnabled = enabled,
                Child = dock
            };
            if (enabled)
            {
                row.MouseEnter += delegate { row.Background = RowHoverBg; };
                row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
                row.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            }
            return row;
        }

        private Border FooterPill(string label, bool danger, Action onClick, Thickness margin)
        {
            Brush normalBg = danger ? DangerBg : PillBg;
            Brush hoverBg = danger ? DangerHoverBg : PillHoverBg;
            var border = new Border
            {
                Height = 30,
                Margin = margin,
                CornerRadius = new CornerRadius(8),
                Background = normalBg,
                BorderBrush = danger ? DangerBorder : PillBorder,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = label,
                    FontSize = 12,
                    FontWeight = danger ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = danger ? DangerText : White(236),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            border.MouseEnter += delegate { border.Background = hoverBg; };
            border.MouseLeave += delegate { border.Background = normalBg; };
            border.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return border;
        }
    }
}
