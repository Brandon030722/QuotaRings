using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using static QuotaRings.Glass;

namespace QuotaRings
{
    // Live2D Lite Studio 风格统一主控制台（820×600 双白卡 + 深松石绿 #116957）
    internal sealed class StudioWindow : Window
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_CAPTION_COLOR = 35;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        // Live2D Studio 精确色板（来自 D:\live2d_studio\bridge\window\src\panel.rs）
        private static readonly Brush BgBrush = FreezeRgb(0xF2, 0xF5, 0xF8);
        private static readonly Brush PaperBrush = FreezeRgb(0xFF, 0xFF, 0xFF);
        private static readonly Brush CardBorderBrush = FreezeRgb(0xE1, 0xE7, 0xED);
        private static readonly Brush InkBrush = FreezeRgb(0x18, 0x25, 0x30);
        private static readonly Brush MutedBrush = FreezeRgb(0x5D, 0x6E, 0x7A);
        private static readonly Brush SubtleBrush = FreezeRgb(0x87, 0x96, 0xA2);
        private static readonly Brush LineBrush = FreezeRgb(0xE8, 0xED, 0xF2);
        private static readonly Brush SoftBrush = FreezeRgb(0xF1, 0xF4, 0xF8);
        private static readonly Brush SoftHoverBrush = FreezeRgb(0xEE, 0xF7, 0xF4);
        private static readonly Brush SoftBorderBrush = FreezeRgb(0xE2, 0xE8, 0xEE);
        private static readonly Brush SegBgBrush = FreezeRgb(0xEA, 0xF0, 0xF4);
        private static readonly Brush AccentBrush = FreezeRgb(0x11, 0x69, 0x57);
        private static readonly Brush AccentHoverBrush = FreezeRgb(0x0D, 0x56, 0x47);
        private static readonly Brush AccentSoftBrush = FreezeRgb(0xE3, 0xF4, 0xEE);
        private static readonly Brush AccentSoftHoverBrush = FreezeRgb(0xD4, 0xEE, 0xE5);
        private static readonly Brush AccentBorderBrush = FreezeRgb(0x9C, 0xD4, 0xC3);
        private static readonly Brush LiveDotBrush = FreezeRgb(0x16, 0xA3, 0x7A);
        private static readonly Brush SkyBarBrush = FreezeRgb(0x02, 0x84, 0xC7);
        private static readonly Brush BlueBgBrush = FreezeRgb(0xEA, 0xF1, 0xFB);
        private static readonly Brush BlueFgBrush = FreezeRgb(0x24, 0x57, 0xA6);
        private static readonly Brush WarnBgBrush = FreezeRgb(0xFF, 0xF4, 0xE5);
        private static readonly Brush WarnBorderBrush = FreezeRgb(0xF3, 0xCC, 0x95);
        private static readonly Brush WarnFgBrush = FreezeRgb(0x99, 0x4A, 0x00);
        private static readonly Brush WarnDotBrush = FreezeRgb(0xD9, 0x77, 0x06);
        private static readonly Brush ErrBgBrush = FreezeRgb(0xFD, 0xEE, 0xED);
        private static readonly Brush ErrHoverBrush = FreezeRgb(0xFA, 0xDC, 0xDA);
        private static readonly Brush ErrBorderBrush = FreezeRgb(0xF1, 0xB5, 0xB2);
        private static readonly Brush ErrFgBrush = FreezeRgb(0xB4, 0x30, 0x25);
        private static readonly Brush IdleDotBrush = FreezeRgb(0xC2, 0xCC, 0xD4);
        private static readonly Brush SliderTrackBg = FreezeRgb(0xE3, 0xE9, 0xEE);

        private static readonly DropShadowEffect CardShadow = CreateCardShadow();

        private readonly Widget widget;
        private readonly Grid root = new Grid();
        private readonly Border leftCardHost;
        private readonly Border rightCardHost;
        private readonly DispatcherTimer flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };

        private int activeTab;
        private int selectedSlot;
        private int previewBg; // 0=暗, 1=浅, 2=紫, 3=绿
        private int previewScale = 100;
        private string flashMessage;
        private bool flashIsError;
        private bool syncing;

        private static Brush FreezeRgb(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static DropShadowEffect CreateCardShadow()
        {
            var fx = new DropShadowEffect
            {
                Color = Color.FromRgb(0x0F, 0x1F, 0x2B),
                BlurRadius = 16,
                ShadowDepth = 3,
                Direction = 270,
                Opacity = 0.07
            };
            fx.Freeze();
            return fx;
        }

        public StudioWindow(Widget widget, int initialTab = 0)
        {
            this.widget = widget;
            activeTab = Math.Max(0, Math.Min(3, initialTab));

            Title = "Quota Rings Studio · 控制台";
            Width = 856;
            Height = 656;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            Background = BgBrush;
            Foreground = InkBrush;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");

            SourceInitialized += delegate { ApplyLightChrome(); };
            KeyDown += OnWindowKeyDown;
            flashTimer.Tick += delegate
            {
                flashTimer.Stop();
                flashMessage = null;
                RenderLeftCard();
            };

            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(392) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            leftCardHost = MakeCardShell();
            Grid.SetColumn(leftCardHost, 0);
            root.Children.Add(leftCardHost);

            rightCardHost = MakeCardShell();
            Grid.SetColumn(rightCardHost, 2);
            root.Children.Add(rightCardHost);

            Content = new Border
            {
                Background = BgBrush,
                Padding = new Thickness(14),
                Child = root
            };
            RenderAll();
        }

        public void SelectTab(int tab)
        {
            activeTab = Math.Max(0, Math.Min(3, tab));
            RenderRightCard();
        }

        public void SyncFromWidget()
        {
            if (syncing || !IsLoaded) return;
            syncing = true;
            try { RenderAll(); }
            finally { syncing = false; }
        }

        private void ApplyLightChrome()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int dark = 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int round = 2;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
                int caption = 0x00F8F5F2; // BGR -> #F2F5F8
                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
                int border = 0x00E8E0D7; // BGR -> #D7E0E8
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { Close(); return; }
            if (Keyboard.Modifiers == ModifierKeys.Alt)
            {
                if (e.SystemKey == Key.D1) { SelectTab(0); e.Handled = true; }
                else if (e.SystemKey == Key.D2) { SelectTab(1); e.Handled = true; }
                else if (e.SystemKey == Key.D3) { SelectTab(2); e.Handled = true; }
                else if (e.SystemKey == Key.D4) { SelectTab(3); e.Handled = true; }
            }
            else if (Keyboard.Modifiers == ModifierKeys.None)
            {
                if (e.Key == Key.R) { widget.RefreshAllNow(); Flash("已向全部活跃来源发起即时刷新"); e.Handled = true; }
                else if (e.Key == Key.B) { widget.OpenReceiptAction(); Flash("正在生成今日 AI 账单小票…"); e.Handled = true; }
            }
        }

        private static Border MakeCardShell()
        {
            return new Border
            {
                Background = PaperBrush,
                BorderBrush = CardBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(15),
                Effect = CardShadow
            };
        }

        private void Flash(string msg, bool error = false)
        {
            flashMessage = msg;
            flashIsError = error;
            flashTimer.Stop();
            flashTimer.Start();
            RenderLeftCard();
        }

        private void RenderAll()
        {
            RenderLeftCard();
            RenderRightCard();
        }

        // =========================================================================
        // LEFT CARD: LIVE WALLPAPER PREVIEW & QUICK STATUS
        // =========================================================================
        private void RenderLeftCard()
        {
            var layout = new DockPanel();

            // 底部提示 / 状态反馈卡片
            Border bottomTip = BuildBottomStatusBox();
            DockPanel.SetDock(bottomTip, Dock.Bottom);
            layout.Children.Add(bottomTip);

            var topStack = new StackPanel();

            // 1. 顶部品牌 + 方案徽章 + 4 壁纸底色色块
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var swatches = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[] swatchLabels = { "暗", "浅", "紫", "绿" };
            Brush[] swatchFills = { FreezeRgb(0x1C, 0x23, 0x2A), FreezeRgb(0xE8, 0xED, 0xF2), FreezeRgb(0x2D, 0x1B, 0x4E), FreezeRgb(0x10, 0x38, 0x32) };
            Brush[] swatchInks = { PaperBrush, InkBrush, PaperBrush, PaperBrush };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                bool sel = previewBg == idx;
                var sw = new Border
                {
                    Width = 24,
                    Height = 20,
                    Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                    CornerRadius = new CornerRadius(6),
                    Background = swatchFills[idx],
                    BorderBrush = sel ? AccentBrush : SoftBorderBrush,
                    BorderThickness = new Thickness(sel ? 1.8 : 1),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock
                    {
                        Text = swatchLabels[idx],
                        FontSize = 11,
                        FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal,
                        Foreground = swatchInks[idx],
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                sw.MouseLeftButtonUp += (s, e) => { previewBg = idx; RenderLeftCard(); };
                swatches.Children.Add(sw);
            }
            DockPanel.SetDock(swatches, Dock.Right);
            header.Children.Add(swatches);

            var brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brandRow.Children.Add(new TextBlock
            {
                Text = "QUOTA RINGS STUDIO",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = SubtleBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            brandRow.Children.Add(new Border
            {
                Background = AccentSoftBrush,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock
                {
                    Text = "方案 " + widget.RingStyleCode,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = AccentBrush
                }
            });
            header.Children.Add(brandRow);
            topStack.Children.Add(header);

            // 2. 实时壁纸预览舞台（360 x 268）
            var stageBorder = new Border
            {
                Height = 268,
                CornerRadius = new CornerRadius(10),
                BorderBrush = CardBorderBrush,
                BorderThickness = new Thickness(1),
                Background = PreviewBackdropBrush(previewBg),
                ClipToBounds = true
            };
            var stageGrid = new Grid();
            stageGrid.Children.Add(BuildLivePreviewWidget());
            var previewTag = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(95, 0, 0, 0)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 2, 8, 2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 10, 8),
                Child = new TextBlock { Text = "实时悬浮窗预览", FontSize = 10.5, Foreground = White(215) }
            };
            stageGrid.Children.Add(previewTag);
            stageBorder.Child = stageGrid;
            topStack.Children.Add(stageBorder);

            // 3. 快捷构图工具栏（横排 / 竖排 / 紧凑 | - 100% +）
            var toolbar = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var zoomGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            zoomGroup.Children.Add(MiniPill("−", false, () => { previewScale = Math.Max(75, previewScale - 10); RenderLeftCard(); }, 28));
            zoomGroup.Children.Add(MiniPill(previewScale == 100 ? "100%" : previewScale + "%·复位", previewScale != 100, () => { previewScale = 100; RenderLeftCard(); }, previewScale == 100 ? 50 : 72, new Thickness(4, 0, 4, 0), true));
            zoomGroup.Children.Add(MiniPill("+", false, () => { previewScale = Math.Min(120, previewScale + 10); RenderLeftCard(); }, 28));
            DockPanel.SetDock(zoomGroup, Dock.Right);
            toolbar.Children.Add(zoomGroup);

            var layoutGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            bool isVert = widget.IsVerticalMode;
            bool isCompact = widget.IsCompactMode;
            layoutGroup.Children.Add(MiniPill("横排", !isVert && !isCompact, () => {
                widget.SetCompactMode(false);
                if (widget.IsVerticalMode) widget.SetDockEdge(SnapEdge.Top);
                Flash("已切换为宽版横排布局");
            }, 52));
            layoutGroup.Children.Add(MiniPill("竖排", isVert && !isCompact, () => {
                widget.SetCompactMode(false);
                if (!widget.IsVerticalMode) widget.SetDockEdge(SnapEdge.Right);
                Flash("已切换为侧边竖排布局");
            }, 52, new Thickness(5, 0, 0, 0)));
            layoutGroup.Children.Add(MiniPill("紧凑", isCompact, () => {
                widget.SetCompactMode(!isCompact);
                Flash(!isCompact ? "已切换为紧凑尺寸" : "已恢复加宽四环");
            }, 52, new Thickness(5, 0, 0, 0)));
            toolbar.Children.Add(layoutGroup);
            topStack.Children.Add(toolbar);

            // 4. 活跃状态栏
            topStack.Children.Add(Hairline(11, 10));
            int activeCount = widget.SlotsSnapshot.Count(s => s != null);
            var statusRow = new DockPanel();
            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            rightBtns.Children.Add(SoftButton("立即刷新", () => { widget.RefreshAllNow(); Flash("已发起全部来源刷新"); }, 74, 30, new Thickness(0, 0, 6, 0)));
            rightBtns.Children.Add(SoftButton(widget.IsVisible ? "收起悬浮窗" : "显示悬浮窗", () => {
                widget.ToggleVisibilityAction();
                Flash(widget.IsVisible ? "悬浮窗已显示" : "悬浮窗已收起到系统托盘");
            }, 84, 30, new Thickness(0)));
            DockPanel.SetDock(rightBtns, Dock.Right);
            statusRow.Children.Add(rightBtns);

            var liveLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            liveLeft.Children.Add(new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = widget.IsVisible ? LiveDotBrush : WarnDotBrush,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            liveLeft.Children.Add(new TextBlock
            {
                Text = $"已启用 {activeCount} / 4 环",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = InkBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            statusRow.Children.Add(liveLeft);
            topStack.Children.Add(statusRow);

            // 5. 副信息行 + 今日账单快捷胶囊
            topStack.Children.Add(Hairline(9, 8));
            var infoRow = new DockPanel();
            var billBadge = SoftAccentButton("今日账单 · " + widget.GetTodayCostSummary(), () => {
                widget.OpenReceiptAction();
                Flash("正在打开今日 AI 账单小票…");
            }, 24, 11.5);
            DockPanel.SetDock(billBadge, Dock.Right);
            infoRow.Children.Add(billBadge);

            long latestUpd = widget.ValuesSnapshot.Max(v => v.Updated);
            string updText = latestUpd > 0
                ? "轮询正常 · 更新于 " + DateTimeOffset.FromUnixTimeSeconds(latestUpd).LocalDateTime.ToString("HH:mm:ss")
                : "等待首次数据同步";
            infoRow.Children.Add(new TextBlock
            {
                Text = updText,
                FontSize = 11.5,
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            topStack.Children.Add(infoRow);

            layout.Children.Add(topStack);
            leftCardHost.Child = layout;
        }

        private Border BuildBottomStatusBox()
        {
            if (!string.IsNullOrEmpty(flashMessage))
            {
                return new Border
                {
                    Margin = new Thickness(0, 10, 0, 0),
                    CornerRadius = new CornerRadius(9),
                    Background = flashIsError ? ErrBgBrush : AccentSoftBrush,
                    BorderBrush = flashIsError ? ErrBorderBrush : AccentBorderBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(11, 9, 11, 9),
                    Child = new TextBlock
                    {
                        Text = (flashIsError ? "!  " : "✓  ") + flashMessage,
                        FontSize = 12,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = flashIsError ? ErrFgBrush : AccentBrush,
                        TextWrapping = TextWrapping.Wrap
                    }
                };
            }

            var tips = new StackPanel();
            tips.Children.Add(new TextBlock
            {
                Text = "左键点击桌面圆环查看双周期详情 · Ctrl+拖动可调换四环顺序",
                FontSize = 11.5,
                Foreground = MutedBrush
            });
            tips.Children.Add(new TextBlock
            {
                Text = "快捷键：R 立即刷新 · B 今日账单 · Alt+1~4 切换控制台页面",
                FontSize = 11.5,
                Foreground = SubtleBrush,
                Margin = new Thickness(0, 2, 0, 0)
            });
            return new Border
            {
                Margin = new Thickness(0, 10, 0, 0),
                CornerRadius = new CornerRadius(9),
                Background = SoftBrush,
                Padding = new Thickness(11, 9, 11, 9),
                Child = tips
            };
        }

        private UIElement BuildLivePreviewWidget()
        {
            if (!widget.IsVisible)
            {
                return new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(236, 255, 255, 255)),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(18, 12, 18, 12),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = "悬浮窗已收起到系统托盘", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = InkBrush, HorizontalAlignment = HorizontalAlignment.Center },
                            new TextBlock { Text = "后台仍会持续统计 Token，点下方可随时恢复", FontSize = 11.5, Foreground = MutedBrush, Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Center }
                        }
                    }
                };
            }

            bool isCompact = widget.IsCompactMode;
            bool isVert = widget.IsVerticalMode;
            string style = widget.RingStyleCode;
            string mode = widget.RingModeCode;
            string readout = widget.ReadoutModeCode;
            double op = widget.GlassOpacityValue / 100.0;
            byte aTop = (byte)Math.Round(Math.Max(58, Math.Min(218, 48 + op * 140)));
            byte aBot = (byte)Math.Round(Math.Max(92, Math.Min(238, 76 + op * 155)));

            var pillBg = new LinearGradientBrush(
                Color.FromArgb(aTop, 16, 26, 38),
                Color.FromArgb(aBot, 8, 14, 22),
                new Point(0, 0), new Point(1, 1));

            var panel = new StackPanel
            {
                Orientation = isVert ? Orientation.Vertical : Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var slots = widget.SlotsSnapshot;
            var values = widget.ValuesSnapshot;
            var order = widget.OrderSnapshot;

            for (int col = 0; col < 4; col++)
            {
                int i = order[col];
                var p = slots[i];
                var a = values[i];
                bool wide = !isCompact;
                bool isDual; Meter m5, mW;
                var dial = Widget.BuildSlotDial(p, a, style, mode, wide, false, out isDual, out m5, out mW);

                var cell = new StackPanel
                {
                    Width = wide ? 82 : 48,
                    Margin = isVert ? new Thickness(2, 4, 2, 4) : new Thickness(2, 0, 2, 0),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                dial.HorizontalAlignment = HorizontalAlignment.Center;
                cell.Children.Add(dial);

                UIElement numEl;
                if (a.Updated == 0)
                {
                    numEl = new TextBlock { Text = p == null ? "+" : "—", FontSize = wide ? 13 : 10, Foreground = White(150), HorizontalAlignment = HorizontalAlignment.Center };
                }
                else if (isDual)
                {
                    numEl = Widget.BuildDualReadout(m5, mW, style, readout, wide);
                }
                else
                {
                    string txt = a.Display();
                    if (m5 != null && mode == "5h") txt = m5.Value.ToString("0") + "%";
                    else if (mW != null && mode == "week") txt = mW.Value.ToString("0") + "%";
                    numEl = new TextBlock { Text = txt, FontSize = wide ? 14 : 10, FontWeight = FontWeights.SemiBold, Foreground = White(244), HorizontalAlignment = HorizontalAlignment.Center };
                }
                var numBox = new Viewbox { Height = wide ? 19 : 14, MaxWidth = wide ? 80 : 46, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 4, 0, 0), Child = numEl };
                cell.Children.Add(numBox);

                if (wide)
                {
                    string shortName = p == null ? "空槽位" :
                        p.Icon() == "codex" ? "Codex" : p.Icon() == "gemini" ? "Gemini" :
                        p.Icon() == "partner" ? "Claude/GPT" : p.Icon() == "claude" ? "Claude" : p.Name;
                    cell.Children.Add(new TextBlock
                    {
                        Text = shortName,
                        FontSize = 10,
                        Foreground = White(180),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }

                panel.Children.Add(cell);
            }

            var glass = new Border
            {
                Background = pillBg,
                BorderBrush = White(95),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(isVert ? 28 : (isCompact ? 18 : 22)),
                Padding = isVert ? new Thickness(10, 12, 10, 12) : new Thickness(10, 10, 10, 9),
                Child = panel,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            double baseFit = isVert ? 0.56 : (isCompact ? 1.0 : 0.88);
            double factor = baseFit * (previewScale / 100.0);
            glass.LayoutTransform = new ScaleTransform(factor, factor);
            return glass;
        }

        private static Brush PreviewBackdropBrush(int mode)
        {
            switch (mode)
            {
                case 1: // 浅
                    return new LinearGradientBrush(Color.FromRgb(0xDB, 0xEA, 0xFE), Color.FromRgb(0xD1, 0xFA, 0xE5), new Point(0, 0), new Point(1, 1));
                case 2: // 紫
                    return new LinearGradientBrush(Color.FromRgb(0x1D, 0x12, 0x38), Color.FromRgb(0x3B, 0x1F, 0x62), new Point(0, 0), new Point(1, 1));
                case 3: // 绿
                    return new LinearGradientBrush(Color.FromRgb(0x0B, 0x26, 0x22), Color.FromRgb(0x13, 0x45, 0x3C), new Point(0, 0), new Point(1, 1));
                default: // 暗暮
                    return new LinearGradientBrush(new GradientStopCollection
                    {
                        new GradientStop(Color.FromRgb(0x18, 0x28, 0x44), 0),
                        new GradientStop(Color.FromRgb(0x28, 0x38, 0x56), 0.52),
                        new GradientStop(Color.FromRgb(0x2A, 0x22, 0x35), 1)
                    }, new Point(0, 0), new Point(1, 1));
            }
        }

        // =========================================================================
        // RIGHT CARD: 4-TAB SEGMENTED CONTROL PANEL
        // =========================================================================
        private void RenderRightCard()
        {
            var layout = new DockPanel();

            // 顶部 4 标签分段栏
            var segBorder = new Border
            {
                Background = SegBgBrush,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 14)
            };
            var segGrid = new UniformGrid { Columns = 4 };
            string[] tabTitles = { "显示与环", "来源管理", "用量账单", "同步系统" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                bool active = activeTab == idx;
                var tab = new Border
                {
                    Height = 30,
                    CornerRadius = new CornerRadius(7),
                    Background = active ? PaperBrush : Brushes.Transparent,
                    BorderBrush = active ? CardBorderBrush : Brushes.Transparent,
                    BorderThickness = new Thickness(active ? 1 : 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock
                    {
                        Text = tabTitles[idx],
                        FontSize = 13,
                        FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                        Foreground = active ? AccentBrush : MutedBrush,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                if (!active)
                {
                    tab.MouseEnter += delegate { tab.Background = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)); };
                    tab.MouseLeave += delegate { tab.Background = Brushes.Transparent; };
                }
                tab.MouseLeftButtonUp += (s, e) => SelectTab(idx);
                segGrid.Children.Add(tab);
            }
            segBorder.Child = segGrid;
            DockPanel.SetDock(segBorder, Dock.Top);
            layout.Children.Add(segBorder);

            UIElement content;
            switch (activeTab)
            {
                case 1: content = BuildTabSources(); break;
                case 2: content = BuildTabUsage(); break;
                case 3: content = BuildTabSync(); break;
                default: content = BuildTabDisplay(); break;
            }
            layout.Children.Add(content);
            rightCardHost.Child = layout;
        }

        // TAB 0: 显示与环
        private UIElement BuildTabDisplay()
        {
            var dock = new DockPanel();

            // 底部 CTA 区
            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            footer.Children.Add(PrimaryButton("打开今日 AI 账单小票", () => {
                widget.OpenReceiptAction();
                Flash("正在打开今日 AI 账单小票…");
            }, 40));
            var subBtns = new UniformGrid { Columns = 2, Margin = new Thickness(0, 8, 0, 0) };
            subBtns.Children.Add(SoftButton("配置 4 个来源槽位", () => SelectTab(1), double.NaN, 34, new Thickness(0, 0, 4, 0)));
            subBtns.Children.Add(SoftButton("手机端加密同步", () => SelectTab(3), double.NaN, 34, new Thickness(4, 0, 0, 0)));
            footer.Children.Add(subBtns);
            DockPanel.SetDock(footer, Dock.Bottom);
            dock.Children.Add(footer);

            var body = new StackPanel();

            // Section 1: 内外双环样式
            string style = widget.RingStyleCode;
            body.Children.Add(SectionHeader("内外双环样式", style == "B" ? "外 每周 · 内 5 小时" : "外 5 小时 · 内 每周"));
            var styleGrid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 8) };
            string[,] styles = { { "A", "双色健身" }, { "B", "统一健康" }, { "C", "仪表盘弧" }, { "D", "5段刻度" } };
            for (int i = 0; i < 4; i++)
            {
                string code = styles[i, 0], name = styles[i, 1];
                styleGrid.Children.Add(OptionPill(name, style == code, () => {
                    widget.SetRingStyle(code);
                    Flash($"已切换为方案 {code}（{name}）");
                }, new Thickness(i == 0 ? 0 : 3, 0, i == 3 ? 0 : 3, 0)));
            }
            body.Children.Add(styleGrid);

            // 主读数
            string readout = widget.ReadoutModeCode;
            body.Children.Add(LabeledRow("主读数", MakeOptionRow(new[] {
                Tuple.Create("双数值", readout == "both", (Action)(() => { widget.SetReadoutMode("both"); Flash("下方读数：5h / 每周双数值"); })),
                Tuple.Create("自动较低", readout == "low", (Action)(() => { widget.SetReadoutMode("low"); Flash("下方读数：自动显示较低周期"); })),
                Tuple.Create("5h 优先", readout == "5h", (Action)(() => { widget.SetReadoutMode("5h"); Flash("下方读数：优先显示 5 小时"); }))
            }), 7));

            // 环显模式
            string rmode = widget.RingModeCode;
            body.Children.Add(LabeledRow("环显模式", MakeOptionRow(new[] {
                Tuple.Create("内外双环", rmode == "dual", (Action)(() => { widget.SetRingMode("dual"); Flash("显示模式：内外双环"); })),
                Tuple.Create("仅 5h", rmode == "5h", (Action)(() => { widget.SetRingMode("5h"); Flash("显示模式：仅 5 小时单环"); })),
                Tuple.Create("仅每周", rmode == "week", (Action)(() => { widget.SetRingMode("week"); Flash("显示模式：仅每周单环"); }))
            }), 8));

            // 玻璃透光滑块行（复刻 Live2D slider_row）
            body.Children.Add(BuildOpacitySliderRow());
            body.Children.Add(Hairline(10, 9));

            // Section 2: 停靠与悬浮行为
            body.Children.Add(SectionHeader("停靠与悬浮行为", "实时生效"));
            SnapEdge curEdge = widget.CurrentDock;
            body.Children.Add(LabeledRow("贴边", MakeOptionRow(new[] {
                Tuple.Create("自由", curEdge == SnapEdge.None, (Action)(() => { widget.SetDockEdge(SnapEdge.None); Flash("已设为自由放置"); })),
                Tuple.Create("左", curEdge == SnapEdge.Left, (Action)(() => { widget.SetDockEdge(SnapEdge.Left); Flash("已吸附到屏幕左侧"); })),
                Tuple.Create("右", curEdge == SnapEdge.Right, (Action)(() => { widget.SetDockEdge(SnapEdge.Right); Flash("已吸附到屏幕右侧"); })),
                Tuple.Create("顶", curEdge == SnapEdge.Top, (Action)(() => { widget.SetDockEdge(SnapEdge.Top); Flash("已吸附到屏幕顶部"); })),
                Tuple.Create("底", curEdge == SnapEdge.Bottom, (Action)(() => { widget.SetDockEdge(SnapEdge.Bottom); Flash("已吸附到屏幕底部"); }))
            }), 7));

            bool startupOn;
            bool startupAvailable = widget.TryGetStartupState(out startupOn);
            body.Children.Add(LabeledRow("开关", MakeOptionRow(new[] {
                Tuple.Create("保持置顶", widget.IsTopmostMode, (Action)(() => {
                    widget.SetTopmostMode(!widget.IsTopmostMode);
                    Flash(widget.IsTopmostMode ? "已开启保持置顶" : "已取消保持置顶");
                })),
                Tuple.Create("边缘吸附", widget.IsSnapMode, (Action)(() => {
                    widget.ToggleSnapMode();
                    Flash(widget.IsSnapMode ? "已开启边缘自动吸附" : "已关闭边缘自动吸附");
                })),
                Tuple.Create("最近优先", widget.IsFollowMode, (Action)(() => {
                    widget.SetFollowMode(!widget.IsFollowMode);
                    Flash(widget.IsFollowMode ? "最近活跃模型将排在首位" : "已固定自定义四环顺序");
                })),
                Tuple.Create("开机自启", startupAvailable && startupOn, (Action)(() => {
                    string err;
                    if (widget.TrySetStartupState(!startupOn, out err))
                    {
                        Flash(!startupOn ? "已开启开机自启动" : "已取消开机自启动");
                        RenderRightCard();
                    }
                    else Flash("自启设置失败：" + (err ?? "请检查权限"), true);
                }))
            }), 0));

            body.Children.Add(Hairline(10, 9));

            // Section 3: 任务完成气泡
            var bubHead = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
            var previewBtn = SoftAccentButton("预览气泡", () => {
                if (widget.CurrentBubbleMode == BubbleMode.Off) Flash("请先开启对话名或仅模型提醒", true);
                else { widget.PreviewBubbleAction(); Flash("已弹出一条示例完成气泡"); }
            }, 24, 11.5);
            DockPanel.SetDock(previewBtn, Dock.Right);
            bubHead.Children.Add(previewBtn);
            bubHead.Children.Add(new TextBlock { Text = "任务完成气泡", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = InkBrush, VerticalAlignment = VerticalAlignment.Center });
            body.Children.Add(bubHead);

            BubbleMode bm = widget.CurrentBubbleMode;
            body.Children.Add(MakeOptionRow(new[] {
                Tuple.Create("显示对话名", bm == BubbleMode.Title, (Action)(() => { widget.SetBubbleModeSetting(BubbleMode.Title); Flash("完成气泡：显示对话标题"); })),
                Tuple.Create("仅显示模型", bm == BubbleMode.Model, (Action)(() => { widget.SetBubbleModeSetting(BubbleMode.Model); Flash("完成气泡：仅显示模型名"); })),
                Tuple.Create("关闭提醒", bm == BubbleMode.Off, (Action)(() => { widget.SetBubbleModeSetting(BubbleMode.Off); Flash("已关闭完成气泡提醒"); }))
            }));

            dock.Children.Add(body);
            return dock;
        }

        private UIElement BuildOpacitySliderRow()
        {
            double val = widget.GlassOpacityValue;
            double ratio = (val - 35.0) / 60.0;
            var row = new Grid { Height = 30 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lbl = new TextBlock { Text = "玻璃透光", FontSize = 12.5, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(lbl, 0);
            row.Children.Add(lbl);

            // 视觉自定义双层滑槽 + 透明交互滑块
            var sliderHost = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Height = 24, Cursor = Cursors.Hand };
            var trackBg = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = SliderTrackBg, VerticalAlignment = VerticalAlignment.Center };
            var trackFill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = AccentBrush, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            var thumb = new Ellipse { Width = 14, Height = 14, Fill = PaperBrush, Stroke = AccentBrush, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            Action<double> updateVisual = v =>
            {
                double r = Math.Max(0, Math.Min(1, (v - 35.0) / 60.0));
                double w = sliderHost.ActualWidth > 16 ? sliderHost.ActualWidth : 178;
                double usable = Math.Max(10, w - 14);
                trackFill.Width = Math.Max(6, usable * r + 7);
                thumb.Margin = new Thickness(usable * r, 0, 0, 0);
            };
            sliderHost.SizeChanged += delegate { updateVisual(widget.GlassOpacityValue); };
            sliderHost.Children.Add(trackBg);
            sliderHost.Children.Add(trackFill);
            sliderHost.Children.Add(thumb);

            bool dragging = false;
            Action<MouseEventArgs> applyPos = e =>
            {
                double w = Math.Max(20, sliderHost.ActualWidth - 14);
                double x = e.GetPosition(sliderHost).X - 7;
                double r = Math.Max(0, Math.Min(1, x / w));
                double nextVal = Math.Round(35.0 + r * 60.0);
                widget.SetGlassOpacity(nextVal);
                updateVisual(nextVal);
            };
            sliderHost.MouseLeftButtonDown += (s, e) => { dragging = true; sliderHost.CaptureMouse(); applyPos(e); };
            sliderHost.MouseMove += (s, e) => { if (dragging && e.LeftButton == MouseButtonState.Pressed) applyPos(e); };
            sliderHost.MouseLeftButtonUp += (s, e) => { if (dragging) { dragging = false; sliderHost.ReleaseMouseCapture(); } };
            sliderHost.MouseWheel += (s, e) => { widget.SetGlassOpacity(widget.GlassOpacityValue + (e.Delta > 0 ? 5 : -5)); e.Handled = true; };
            updateVisual(val);

            Grid.SetColumn(sliderHost, 1);
            row.Children.Add(sliderHost);

            var minus = MiniPill("−", false, () => widget.SetGlassOpacity(widget.GlassOpacityValue - 5), 26);
            Grid.SetColumn(minus, 2);
            row.Children.Add(minus);

            var valText = new TextBlock { Text = $"{val:0}%", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = InkBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(valText, 3);
            row.Children.Add(valText);

            var plus = MiniPill("+", false, () => widget.SetGlassOpacity(widget.GlassOpacityValue + 5), 26);
            Grid.SetColumn(plus, 4);
            row.Children.Add(plus);
            return row;
        }

        // TAB 1: 来源管理（复刻 Live2D 模型库列表）
        private UIElement BuildTabSources()
        {
            var dock = new DockPanel();
            var slots = widget.SlotsSnapshot;
            var values = widget.ValuesSnapshot;
            var notices = widget.NoticesSnapshot;
            var order = widget.OrderSnapshot;

            if (selectedSlot < 0 || selectedSlot > 3) selectedSlot = 0;
            int activeSlotIdx = order[selectedSlot];
            var curProfile = slots[activeSlotIdx];

            // 底部动作区
            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            footer.Children.Add(SoftAccentFullButton(curProfile == null ? $"为第 {selectedSlot + 1} 环配置来源…" : "更换 / 编辑此环来源…", () => {
                widget.ConfigureSlotAction(activeSlotIdx);
            }, 36));
            var sub = new UniformGrid { Columns = 2, Margin = new Thickness(0, 8, 0, 0) };
            sub.Children.Add(SoftButton("置为第 1 环", () => {
                widget.MoveSlotToFirst(activeSlotIdx);
                selectedSlot = 0;
                Flash("已将该来源调整至第 1 环");
            }, double.NaN, 34, new Thickness(0, 0, 4, 0), selectedSlot == 0 || curProfile == null));
            sub.Children.Add(DangerButton("移除此环配置", () => {
                widget.ClearSlotAction(activeSlotIdx);
                Flash("已断开此环配置（保留历史统计）");
            }, 34, new Thickness(4, 0, 0, 0), curProfile == null));
            footer.Children.Add(sub);
            DockPanel.SetDock(footer, Dock.Bottom);
            dock.Children.Add(footer);

            var body = new StackPanel();

            // 顶部快捷操作双按钮
            var topBar = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var addBtn = PrimaryButton("+ 配置 / 添加来源", () => {
                int emptyIdx = Array.FindIndex(slots, s => s == null);
                widget.ConfigureSlotAction(emptyIdx >= 0 ? emptyIdx : activeSlotIdx);
            }, 36);
            Grid.SetColumn(addBtn, 0);
            topBar.Children.Add(addBtn);
            bool claudeOn = !widget.IsDemoMode && ClaudeStatus.Connected();
            var claudeBtn = SoftButton(claudeOn ? "断开 Claude 状态栏" : "连接 Claude 状态栏", () => widget.ConnectClaudeAction(), double.NaN, 36, new Thickness(0));
            Grid.SetColumn(claudeBtn, 2);
            topBar.Children.Add(claudeBtn);
            body.Children.Add(topBar);

            body.Children.Add(new TextBlock
            {
                Text = "点击任意槽位查看详情与编辑，内置本地源无需填写密钥",
                FontSize = 11.5,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 0, 0, 10)
            });

            int configured = slots.Count(s => s != null);
            body.Children.Add(SectionHeader($"四个圆环槽位 ({configured} / 4)", "按显示顺序排列"));

            // 4 个可点击槽位行
            for (int pos = 0; pos < 4; pos++)
            {
                int posCapture = pos;
                int slotIdx = order[pos];
                var p = slots[slotIdx];
                var a = values[slotIdx];
                string notice = notices[slotIdx];
                bool isSel = pos == selectedSlot;

                var rowDock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };

                // 右侧双徽章
                var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (p != null)
                {
                    string kindTag = p.Local ? "本地" : (!string.IsNullOrEmpty(p.SwitchId) ? "Switch" : "网关");
                    badges.Children.Add(BadgePill(kindTag, PaperBrush, SoftBorderBrush, MutedBrush));

                    Meter m5, mW;
                    string statusTxt;
                    Brush sbBg, sbFg;
                    if (a.Updated > 0 && a.GetDualMeters(out m5, out mW))
                    {
                        statusTxt = $"{m5.Value:0}% / {mW.Value:0}%";
                        sbBg = isSel ? AccentBrush : AccentSoftBrush;
                        sbFg = isSel ? PaperBrush : AccentBrush;
                    }
                    else if (a.Updated > 0)
                    {
                        statusTxt = a.Display();
                        sbBg = isSel ? AccentBrush : AccentSoftBrush;
                        sbFg = isSel ? PaperBrush : AccentBrush;
                    }
                    else
                    {
                        statusTxt = string.IsNullOrEmpty(notice) ? "等待同步" : "待更新";
                        sbBg = WarnBgBrush;
                        sbFg = WarnFgBrush;
                    }
                    var stPill = BadgePill(statusTxt, sbBg, null, sbFg);
                    stPill.Margin = new Thickness(5, 0, 0, 0);
                    badges.Children.Add(stPill);
                }
                else
                {
                    badges.Children.Add(BadgePill("空槽位", PaperBrush, SoftBorderBrush, SubtleBrush));
                }
                DockPanel.SetDock(badges, Dock.Right);
                rowDock.Children.Add(badges);

                var leftInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Brush dotColor = p == null ? IdleDotBrush : (a.Updated > 0 && notice == null ? LiveDotBrush : WarnDotBrush);
                leftInfo.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = dotColor, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center });
                leftInfo.Children.Add(new TextBlock
                {
                    Text = p == null ? $"第 {pos + 1} 环 · 未配置" : p.Name,
                    FontSize = 13,
                    FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = p == null ? SubtleBrush : InkBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                rowDock.Children.Add(leftInfo);

                var rowCard = new Border
                {
                    Height = 42,
                    Margin = new Thickness(0, 0, 0, 7),
                    Padding = new Thickness(11, 0, 10, 0),
                    CornerRadius = new CornerRadius(8),
                    Background = isSel ? AccentSoftBrush : SoftBrush,
                    BorderBrush = isSel ? AccentBrush : SoftBorderBrush,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Child = rowDock
                };
                if (!isSel)
                {
                    rowCard.MouseEnter += delegate { rowCard.BorderBrush = AccentBorderBrush; rowCard.Background = SoftHoverBrush; };
                    rowCard.MouseLeave += delegate { rowCard.BorderBrush = SoftBorderBrush; rowCard.Background = SoftBrush; };
                }
                rowCard.MouseLeftButtonUp += (s, e) => { selectedSlot = posCapture; RenderRightCard(); };
                body.Children.Add(rowCard);
            }

            // 选中槽位摘要卡片
            var selArchive = values[activeSlotIdx];
            string selTitle = curProfile == null ? $"第 {selectedSlot + 1} 环 · 未配置" : $"{curProfile.Name}（第 {selectedSlot + 1} 环）";
            string selDetail;
            if (curProfile == null)
                selDetail = "点击下方按钮可接入 ChatGPT Codex、Antigravity、Claude Code、DeepSeek、OpenRouter 或自定义网关。";
            else if (!string.IsNullOrEmpty(notices[activeSlotIdx]) && selArchive.Updated == 0)
                selDetail = $"状态提示：{notices[activeSlotIdx]}";
            else
            {
                Meter m5, mW;
                if (selArchive.GetDualMeters(out m5, out mW))
                    selDetail = $"5 小时剩余 {m5.Value:0}%（{Widget.ClockFor(m5.ResetAt, m5.Value, true)}） · 每周剩余 {mW.Value:0}%（{Widget.ClockFor(mW.ResetAt, mW.Value, true)}）";
                else
                    selDetail = $"当前读数：{selArchive.Display()} · {(curProfile.Local ? "本机自动采集" : curProfile.Server)}";
            }

            var detailBox = new Border
            {
                Margin = new Thickness(0, 4, 0, 0),
                CornerRadius = new CornerRadius(9),
                Background = SoftBrush,
                BorderBrush = SoftBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 9, 11, 9),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = "当前选中：" + selTitle, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = InkBrush },
                        new TextBlock { Text = selDetail, FontSize = 11.5, Foreground = MutedBrush, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap }
                    }
                }
            };
            body.Children.Add(detailBox);

            dock.Children.Add(body);
            return dock;
        }

        // TAB 2: 用量账单（复刻 Live2D 2x2 指标卡）
        private UIElement BuildTabUsage()
        {
            var dock = new DockPanel();
            var slots = widget.SlotsSnapshot;
            var values = widget.ValuesSnapshot;
            var prices = widget.PricesBook;

            long todayTokens = 0, weekTokens = 0;
            int todayReqs = 0;
            string activeModel = null;
            var sourceBars = new List<Tuple<string, long, int>>();

            var todayKey = DateTime.Now.ToString("yyyy-MM-dd");
            var weekCutoff = DateTime.Now.Date.AddDays(-6);

            for (int i = 0; i < 4; i++)
            {
                if (slots[i] == null) continue;
                var a = values[i];
                if (activeModel == null && Sources.ValidModel(a.Model)) activeModel = a.Model;
                if (a.Days.ContainsKey(todayKey))
                {
                    todayTokens += a.Days[todayKey].Tokens;
                    todayReqs += a.Days[todayKey].Requests ?? a.Days[todayKey].Calls.Count;
                }
                long srcWeekTok = 0;
                int srcWeekReq = 0;
                foreach (var kv in a.Days)
                {
                    DateTime dt;
                    if (DateTime.TryParse(kv.Key, out dt) && dt.Date >= weekCutoff)
                    {
                        srcWeekTok += kv.Value.Tokens;
                        srcWeekReq += kv.Value.Requests ?? kv.Value.Calls.Count;
                    }
                }
                weekTokens += srcWeekTok;
                if (srcWeekTok > 0) sourceBars.Add(Tuple.Create(slots[i].Name, srcWeekTok, srcWeekReq));
            }

            // 底部动作
            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            footer.Children.Add(PrimaryButton("生成今日 AI 账单小票 (HTML)", () => {
                widget.OpenReceiptAction();
                Flash("正在浏览器中打开交互式每日小票…");
            }, 40));
            footer.Children.Add(SoftButton(
                activeModel != null ? $"自定义「{activeModel}」模型单价" : "暂无活跃模型可配置单价",
                () => { if (activeModel != null) widget.EditModelRateAction(activeModel); },
                double.NaN, 34, new Thickness(0, 8, 0, 0), activeModel == null));
            DockPanel.SetDock(footer, Dock.Bottom);
            dock.Children.Add(footer);

            var body = new StackPanel();
            body.Children.Add(SectionHeader("今日用量与费用", "按 ModelRates.tsv 估算"));

            var grid2x2 = new UniformGrid { Columns = 2, Rows = 2 };
            grid2x2.Children.Add(MetricCard("今日总 Token", FormatTokens(todayTokens), InkBrush, new Thickness(0, 0, 5, 8)));
            grid2x2.Children.Add(MetricCard("今日估算花费", widget.GetTodayCostSummary(), AccentBrush, new Thickness(5, 0, 0, 8)));
            grid2x2.Children.Add(MetricCard("今日调用次数", $"{todayReqs:N0} 次", InkBrush, new Thickness(0, 0, 5, 0)));
            grid2x2.Children.Add(MetricCard("近 7 日累计", FormatTokens(weekTokens), InkBrush, new Thickness(5, 0, 0, 0)));
            body.Children.Add(grid2x2);

            body.Children.Add(Hairline(14, 12));
            body.Children.Add(SectionHeader("各来源近 7 日占比", "本机会话统计"));

            if (sourceBars.Count == 0)
            {
                body.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Background = SoftBrush,
                    Padding = new Thickness(12, 14, 12, 14),
                    Child = new TextBlock { Text = "近 7 日尚无本机 Token 调用记录，使用 Codex / Antigravity / Claude Code 后会自动汇总。", FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap }
                });
            }
            else
            {
                long totalBar = Math.Max(1, sourceBars.Sum(x => x.Item2));
                Brush[] barColors = { AccentBrush, SkyBarBrush, LiveDotBrush, SubtleBrush };
                for (int idx = 0; idx < sourceBars.Count; idx++)
                {
                    var item = sourceBars[idx];
                    double ratio = (double)item.Item2 / totalBar;
                    var block = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
                    var topLine = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                    var rightTxt = new TextBlock { Text = $"{FormatTokens(item.Item2)} · {item.Item3:N0} 次", FontSize = 11.5, Foreground = MutedBrush };
                    DockPanel.SetDock(rightTxt, Dock.Right);
                    topLine.Children.Add(rightTxt);
                    topLine.Children.Add(new TextBlock { Text = item.Item1, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = InkBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                    block.Children.Add(topLine);

                    var barHost = new Grid { Height = 7 };
                    barHost.Children.Add(new Border { CornerRadius = new CornerRadius(3.5), Background = LineBrush });
                    barHost.Children.Add(new Border { CornerRadius = new CornerRadius(3.5), Background = barColors[idx % barColors.Length], HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(8, 356.0 * ratio) });
                    block.Children.Add(barHost);
                    body.Children.Add(block);
                }
            }

            dock.Children.Add(body);
            return dock;
        }

        // TAB 3: 同步系统
        private UIElement BuildTabSync()
        {
            var dock = new DockPanel();

            // 底部按钮
            var footer = new UniformGrid { Columns = 2, Margin = new Thickness(0, 10, 0, 0) };
            footer.Children.Add(SoftButton("检查上游更新", () => { widget.CheckUpdatesAction(); Flash("正在检查 GitHub Release 更新…"); }, double.NaN, 34, new Thickness(0, 0, 4, 0)));
            footer.Children.Add(DangerButton("退出软件", () => widget.ExitWidget(), 34, new Thickness(4, 0, 0, 0), false));
            DockPanel.SetDock(footer, Dock.Bottom);
            dock.Children.Add(footer);

            var body = new StackPanel();

            // 1. 手机端加密同步
            bool phoneConnected = !widget.IsDemoMode && PhoneRelay.IsConnected();
            var syncHead = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var syncBadge = BadgePill(phoneConnected ? "已连接" : "未配对",
                phoneConnected ? AccentSoftBrush : SoftBrush,
                phoneConnected ? AccentBorderBrush : SoftBorderBrush,
                phoneConnected ? AccentBrush : MutedBrush);
            DockPanel.SetDock(syncBadge, Dock.Right);
            syncHead.Children.Add(syncBadge);
            syncHead.Children.Add(new TextBlock { Text = "手机端加密同步", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = InkBrush, VerticalAlignment = VerticalAlignment.Center });
            body.Children.Add(syncHead);

            var phoneCard = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = SoftBrush,
                BorderBrush = SoftBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 11, 12, 11),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var phoneGrid = new DockPanel();
            var qrBox = new Border
            {
                Width = 48,
                Height = 48,
                CornerRadius = new CornerRadius(8),
                Background = PaperBrush,
                BorderBrush = CardBorderBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0),
                Child = GlyphIcon("qr", 24, AccentBrush, 1.5)
            };
            DockPanel.SetDock(qrBox, Dock.Left);
            phoneGrid.Children.Add(qrBox);
            phoneGrid.Children.Add(new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = "ChaCha20-Poly1305 端到端加密", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = InkBrush },
                    new TextBlock { Text = "扫码配对 Android APK 或 iOS Scriptable 小组件，自动同步桌面四环余量。", FontSize = 11.5, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) }
                }
            });
            phoneCard.Child = phoneGrid;
            body.Children.Add(phoneCard);

            body.Children.Add(PrimaryButton(phoneConnected ? "管理手机同步配对…" : "开始扫码配对手机…", () => {
                widget.OpenPhoneSyncAction();
            }, 34));

            body.Children.Add(Hairline(14, 12));

            // 2. 采集诊断卡片
            body.Children.Add(SectionHeader("采集状态诊断", "实时检测"));
            var issues = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                var p = widget.SlotsSnapshot[i];
                if (p == null) continue;
                var n = widget.NoticesSnapshot[i];
                if (!string.IsNullOrEmpty(n) && widget.ValuesSnapshot[i].Updated == 0)
                {
                    string extra = p.Icon() == "codex"
                        ? "（仅 Chat 云端对话不写本地日志，切到 Codex Local 模式发 1 条消息即可上报）"
                        : "";
                    issues.Add($"{p.Name}：{n}{extra}");
                }
            }
            if (issues.Count > 0)
            {
                body.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = WarnBgBrush,
                    BorderBrush = WarnBorderBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(11, 9, 11, 9),
                    Child = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = $"检测到 {issues.Count} 个来源等待有效读数", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = WarnFgBrush },
                            new TextBlock { Text = string.Join("\n", issues), FontSize = 11.5, Foreground = WarnFgBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) }
                        }
                    }
                });
            }
            else
            {
                body.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = AccentSoftBrush,
                    BorderBrush = AccentBorderBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(11, 9, 11, 9),
                    Child = new TextBlock { Text = "✓  全部已配置来源均已获取有效额度读数", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush }
                });
            }

            body.Children.Add(Hairline(14, 12));

            // 3. 版本与本地数据目录
            var verRow = new DockPanel();
            var openDirBtn = SoftButton("打开数据目录", () => {
                try
                {
                    using (Process.Start(new ProcessStartInfo(Storage.Folder) { UseShellExecute = true })) { }
                    Flash("已在资源管理器中打开数据目录");
                }
                catch { Flash("无法打开数据目录", true); }
            }, 96, 30, new Thickness(8, 0, 0, 0));
            DockPanel.SetDock(openDirBtn, Dock.Right);
            verRow.Children.Add(openDirBtn);
            verRow.Children.Add(new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = "Quota Rings · Studio 双环版 v1.6.14", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = InkBrush },
                    new TextBlock { Text = Storage.Folder, FontSize = 11, Foreground = SubtleBrush, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) }
                }
            });
            body.Children.Add(verRow);

            dock.Children.Add(body);
            return dock;
        }

        // =========================================================================
        // SHARED LIVE2D-STYLE UI PRIMITIVES
        // =========================================================================
        private static string FormatTokens(long tokens)
        {
            if (tokens >= 1000000) return (tokens / 1000000.0).ToString("0.00") + "M";
            if (tokens >= 1000) return (tokens / 1000.0).ToString("0.0") + "K";
            return tokens.ToString("N0");
        }

        private static Border Hairline(double top, double bottom)
        {
            return new Border { Height = 1, Background = LineBrush, Margin = new Thickness(0, top, 0, bottom) };
        }

        private static DockPanel SectionHeader(string title, string rightSub)
        {
            var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            if (!string.IsNullOrEmpty(rightSub))
            {
                var sub = new TextBlock { Text = rightSub, FontSize = 11.5, Foreground = SubtleBrush, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(sub, Dock.Right);
                dock.Children.Add(sub);
            }
            dock.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = InkBrush, VerticalAlignment = VerticalAlignment.Center });
            return dock;
        }

        private static Grid LabeledRow(string label, UIElement control, double bottomMargin)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, bottomMargin) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var lbl = new TextBlock { Text = label, FontSize = 12.5, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(lbl, 0);
            g.Children.Add(lbl);
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            return g;
        }

        private UniformGrid MakeOptionRow(Tuple<string, bool, Action>[] items)
        {
            var ug = new UniformGrid { Columns = items.Length };
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                ug.Children.Add(OptionPill(it.Item1, it.Item2, it.Item3, new Thickness(i == 0 ? 0 : 3, 0, i == items.Length - 1 ? 0 : 3, 0)));
            }
            return ug;
        }

        private static Border OptionPill(string text, bool active, Action onClick, Thickness margin)
        {
            Brush bg = active ? AccentBrush : SoftBrush;
            Brush hoverBg = active ? AccentHoverBrush : SoftHoverBrush;
            Brush bdr = active ? AccentBrush : SoftBorderBrush;
            var border = new Border
            {
                Height = 30,
                Margin = margin,
                CornerRadius = new CornerRadius(8),
                Background = bg,
                BorderBrush = bdr,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = active ? PaperBrush : InkBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            border.MouseEnter += delegate { border.Background = hoverBg; if (!active) border.BorderBrush = AccentBorderBrush; };
            border.MouseLeave += delegate { border.Background = bg; border.BorderBrush = bdr; };
            border.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return border;
        }

        private static Border MiniPill(string text, bool active, Action onClick, double width, Thickness? margin = null, bool softAccentWhenActive = false)
        {
            Brush bg = active ? (softAccentWhenActive ? AccentSoftBrush : AccentBrush) : SoftBrush;
            Brush hoverBg = active ? (softAccentWhenActive ? AccentSoftHoverBrush : AccentHoverBrush) : SoftHoverBrush;
            Brush bdr = active ? (softAccentWhenActive ? AccentBorderBrush : AccentBrush) : SoftBorderBrush;
            Brush fg = active ? (softAccentWhenActive ? AccentBrush : PaperBrush) : InkBrush;
            var b = new Border
            {
                Width = width,
                Height = 26,
                Margin = margin ?? new Thickness(0),
                CornerRadius = new CornerRadius(7),
                Background = bg,
                BorderBrush = bdr,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11.5,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = fg,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            b.MouseEnter += delegate { b.Background = hoverBg; };
            b.MouseLeave += delegate { b.Background = bg; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        private static Border PrimaryButton(string text, Action onClick, double height)
        {
            var b = new Border
            {
                Height = height,
                CornerRadius = new CornerRadius(9),
                Background = AccentBrush,
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = PaperBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            b.MouseEnter += delegate { b.Background = AccentHoverBrush; };
            b.MouseLeave += delegate { b.Background = AccentBrush; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        private static Border SoftButton(string text, Action onClick, double width, double height, Thickness margin, bool disabled = false)
        {
            var b = new Border
            {
                Height = height,
                Margin = margin,
                CornerRadius = new CornerRadius(8),
                Background = SoftBrush,
                BorderBrush = SoftBorderBrush,
                BorderThickness = new Thickness(1),
                Cursor = disabled ? Cursors.Arrow : Cursors.Hand,
                IsEnabled = !disabled,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    Foreground = disabled ? SubtleBrush : InkBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (!double.IsNaN(width)) b.Width = width;
            if (!disabled)
            {
                b.MouseEnter += delegate { b.Background = SoftHoverBrush; b.BorderBrush = AccentBorderBrush; };
                b.MouseLeave += delegate { b.Background = SoftBrush; b.BorderBrush = SoftBorderBrush; };
                b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            }
            return b;
        }

        private static Border SoftAccentButton(string text, Action onClick, double height, double fontSize)
        {
            var b = new Border
            {
                Height = height,
                CornerRadius = new CornerRadius(height / 2.0),
                Background = AccentSoftBrush,
                BorderBrush = AccentBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 0, 10, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = fontSize,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = AccentBrush,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            b.MouseEnter += delegate { b.Background = AccentSoftHoverBrush; };
            b.MouseLeave += delegate { b.Background = AccentSoftBrush; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        private static Border SoftAccentFullButton(string text, Action onClick, double height)
        {
            var b = new Border
            {
                Height = height,
                CornerRadius = new CornerRadius(9),
                Background = AccentSoftBrush,
                BorderBrush = AccentBorderBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = AccentBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            b.MouseEnter += delegate { b.Background = AccentSoftHoverBrush; };
            b.MouseLeave += delegate { b.Background = AccentSoftBrush; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        private static Border DangerButton(string text, Action onClick, double height, Thickness margin, bool disabled)
        {
            var b = new Border
            {
                Height = height,
                Margin = margin,
                CornerRadius = new CornerRadius(8),
                Background = disabled ? SoftBrush : ErrBgBrush,
                BorderBrush = disabled ? SoftBorderBrush : ErrBorderBrush,
                BorderThickness = new Thickness(1),
                Cursor = disabled ? Cursors.Arrow : Cursors.Hand,
                IsEnabled = !disabled,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    FontWeight = disabled ? FontWeights.Normal : FontWeights.SemiBold,
                    Foreground = disabled ? SubtleBrush : ErrFgBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (!disabled)
            {
                b.MouseEnter += delegate { b.Background = ErrHoverBrush; };
                b.MouseLeave += delegate { b.Background = ErrBgBrush; };
                b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            }
            return b;
        }

        private static Border BadgePill(string text, Brush bg, Brush border, Brush fg)
        {
            return new Border
            {
                Background = bg,
                BorderBrush = border ?? Brushes.Transparent,
                BorderThickness = new Thickness(border == null ? 0 : 1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 2, 7, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = fg }
            };
        }

        private static Border MetricCard(string title, string value, Brush valueBrush, Thickness margin)
        {
            return new Border
            {
                Margin = margin,
                CornerRadius = new CornerRadius(10),
                Background = SoftBrush,
                BorderBrush = SoftBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = title, FontSize = 11.5, Foreground = MutedBrush },
                        new TextBlock { Text = value, FontSize = 16.5, FontWeight = FontWeights.Bold, Foreground = valueBrush, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                }
            };
        }
    }
}
