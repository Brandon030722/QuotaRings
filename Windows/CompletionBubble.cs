using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using static QuotaRings.Glass;

namespace QuotaRings
{
    partial class Widget
    {
        readonly ConversationScanner conversations = new ConversationScanner();
        readonly CompletionFilter completions = new CompletionFilter();
        readonly Queue<TurnDone> pending = new Queue<TurnDone>();
        readonly DispatcherTimer bubbleTimer = new DispatcherTimer();
        bool scanning;
        long nextScan;
        Window bubble;
        TurnDone current;
        Rect? detachedArea;
        bool fading;
        BubbleMode Mode => options.Bubbles == "off" ? BubbleMode.Off : options.Bubbles == "model" ? BubbleMode.Model : BubbleMode.Title;

        async void ScanConversations()
        {
            scanning = true;
            try
            {
                bool names = Mode == BubbleMode.Title;
                var delta = await Task.Run(() => conversations.Scan(names));
                // Continue accounting while the user keeps the card in the tray.
                if (!exiting) ApplyConversations(delta);
            }
            catch (Exception e) when (e is System.IO.IOException || e is ArgumentException || e is UnauthorizedAccessException ||
                e is DllNotFoundException || e is EntryPointNotFoundException || e is NotSupportedException)
            {
                nextScan = Sources.Now + 10;
            }
            finally { scanning = false; }
        }

        void ApplyConversations(ConversationChanges changes)
        {
            bool redraw = false;
            foreach (var pair in changes.Usage)
            {
                if (pair.Value.Count == 0) continue;
                int i = Array.FindIndex(slots,p => p?.Icon() == pair.Key);
                try
                {
                    var archive = i >= 0 ? values[i] : Storage.Load(pair.Key,new Archive());
                    if (!ConversationChanges.Apply(archive,pair.Value)) continue;
                    if (!demo) Storage.Save(pair.Key,archive);
                    redraw |= selected >= 0 && i == selected;
                }
                catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException ||
                    e is ArgumentException || e is InvalidOperationException)
                {
                    if (i >= 0) notices[i] = BillingWriteFailure;
                }
            }
            if (redraw) DrawDetails();
            foreach (var item in completions.Take(changes.Finished)) Enqueue(item);
        }

        MenuItem BubbleMenu()
        {
            var list = new MenuItem { Header = "任务完成气泡" };
            foreach (var mode in new[] { BubbleMode.Title, BubbleMode.Model, BubbleMode.Off })
            {
                var item = new MenuItem { Header = mode == BubbleMode.Title ? "显示对话名" :
                    mode == BubbleMode.Model ? "仅显示模型" : "关闭提醒", IsChecked=Mode == mode };
                item.Click += delegate {
                    ClearBubbles();
                    options.Bubbles = mode.ToString().ToLowerInvariant();
                    Antigravity.ShowNames = mode == BubbleMode.Title;
                    SaveView();
                };
                list.Items.Add(item);
            }
            list.Items.Add(new Separator());
            var preview = new MenuItem { Header="预览气泡",IsEnabled=Mode != BubbleMode.Off };
            preview.Click += delegate {
                var index = selected >= 0 ? selected : order[0];
                var source = slots[index]?.Icon() ?? "codex";
                Enqueue(new TurnDone(source,values[index].Model ?? slots[index]?.Name ?? "Codex",
                    "示例 · 整理今日用量",DateTimeOffset.Now,Guid.NewGuid().ToString()));
            };
            list.Items.Add(preview);
            return list;
        }

        void ClearBubbles()
        {
            pending.Clear();
            bubbleTimer.Stop();
            current = null;
            detachedArea = null;
            fading = false;
            if (bubble != null)
            {
                bubble.BeginAnimation(OpacityProperty,null);
                bubble.Hide();
                bubble.Topmost = false;
                bubble.Content = null;
            }
        }

        void Enqueue(TurnDone item)
        {
            if (!IsVisible || exiting || Mode == BubbleMode.Off) return;
            if (!demo) CheckFullscreen();
            if (fullscreen || trayPending || (!demo && Fullscreen.ForegroundIsFullscreen())) return;
            if (pending.Count >= 20) pending.Dequeue();
            pending.Enqueue(item);
            if (current == null) NextBubble();
        }

        [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
        static extern int GetStyle(IntPtr handle,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")]
        static extern int SetStyle(IntPtr handle,int index,int style);

        void NextBubble()
        {
            if (pending.Count == 0 || Mode == BubbleMode.Off || !IsVisible || fullscreen || exiting) { ClearBubbles(); return; }
            if (bubble == null)
            {
                bubble = new Window { WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent,
                    ShowInTaskbar=false, ShowActivated=false, Focusable=false, IsHitTestVisible=false, ResizeMode=ResizeMode.NoResize,
                    Height=62, Owner=this, Title="Quota Rings · 任务完成",
                    FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI") };
                bubble.SourceInitialized += delegate {
                    var handle = new WindowInteropHelper(bubble).Handle;
                    // Extended styles: pass clicks through, do not activate, hide from Alt-Tab.
                    SetStyle(handle,-20,GetStyle(handle,-20) | 0x20 | 0x08000000 | 0x80);
                };
                bubbleTimer.Tick += delegate {
                    bubbleTimer.Stop();
                    if (!SystemParameters.ClientAreaAnimation) { NextBubble(); return; }
                    fading = true;
                    SlideEdge(false);
                    var exiting = current;
                    var fade = new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(200));
                    fade.Completed += delegate { if (current == exiting) NextBubble(); };
                    bubble.BeginAnimation(OpacityProperty,fade);
                };
            }
            current = pending.Dequeue();
            fading = false;
            detachedArea = null;
            ShowBubble(CurrentRoute());
        }

        int BubbleSlot() => Array.FindIndex(slots,p => p != null &&
            (p.Icon() == current.Source || (!p.Local && Storage.Key(p) == current.Source)));

        BubbleRoute CurrentRoute()
        {
            bool silent = fullscreen || (!demo && Fullscreen.ForegroundIsFullscreen());
            int slot = BubbleSlot();
            bool exposed = slot >= 0;
            if (exposed && !demo && !silent && !detachedArea.HasValue)
            {
                int column = Array.IndexOf(order,slot);
                Point hit = PointToScreen(new Point(EdgeSnap.Mix(Center(column),Width/2,portrait),
                    EdgeSnap.Mix(options.Compact ? 41.3 : 51.5,RowCenter(column),portrait)));
                exposed = Fullscreen.RingExposed(new WindowInteropHelper(this).Handle,hit.X,hit.Y);
            }
            return BubblePlacement.Route(IsVisible && !trayPending && !exiting,silent,exposed,detachedArea.HasValue);
        }

        void CheckActiveBubble()
        {
            if (current == null || fading) return;
            var route = CurrentRoute();
            if (route == BubbleRoute.Silent || (route == BubbleRoute.Left && !detachedArea.HasValue)) ShowBubble(route);
        }

        void ShowBubble(BubbleRoute route)
        {
            if (route == BubbleRoute.Silent) { ClearBubbles(); return; }
            bubbleTimer.Stop();
            bool detached = route == BubbleRoute.Left;
            if (detached) detachedArea = WorkArea(atPointer:true);
            PositionBubble();
            bubble.BeginAnimation(OpacityProperty,null);
            bubble.Opacity = 1;
            bubble.Show();
            if (!demo && SystemParameters.ClientAreaAnimation)
            {
                SlideEdge(true);
                bubble.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(detached ? 260 : 160)));
            }
            bubbleTimer.Interval = TimeSpan.FromSeconds(detached || pending.Count > 0 ? 3 : 4.2);
            bubbleTimer.Start();
        }

        void SlideEdge(bool entering)
        {
            if (!detachedArea.HasValue || !(bubble.Content is Border viewport) || !(viewport.Child is Canvas canvas)) return;
            var slide = new TranslateTransform();
            canvas.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(
                entering ? -bubble.Width : 0, entering ? 0 : -bubble.Width,
                TimeSpan.FromMilliseconds(entering ? 260 : 200)) {
                    EasingFunction = new CubicEase { EasingMode = entering ? EasingMode.EaseOut : EasingMode.EaseIn }
                });
        }

        // One closed contour keeps the outline out of the joint between the body and the tip.
        internal static StreamGeometry BubbleOutline(double width, double height, bool above, double? pointer)
        {
            const double left = 0.5, top = 0.5, radius = 17;
            double right = width - 0.5, bottom = height - 7.5;
            Point At(double x, double y) => new Point(x, above ? y : height - y);
            var sweep = above ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
            var size = new Size(radius, radius);
            var shape = new StreamGeometry();
            using (var pen = shape.Open())
            {
                pen.BeginFigure(At(left + radius, top), true, true);
                pen.LineTo(At(right - radius, top), true, true);
                pen.ArcTo(At(right, top + radius), size, 0, false, sweep, true, true);
                pen.LineTo(At(right, bottom - radius), true, true);
                pen.ArcTo(At(right - radius, bottom), size, 0, false, sweep, true, true);
                if (pointer.HasValue)
                {
                    double x = pointer.Value, tip = bottom + 7;
                    double wing = Math.Min(10, Math.Min(x - left - radius, right - radius - x));
                    pen.LineTo(At(x + wing, bottom), true, true);
                    pen.BezierTo(At(x + wing * 0.53, bottom), At(x + 1.7, tip), At(x, tip), true, true);
                    pen.BezierTo(At(x - 1.7, tip), At(x - wing * 0.53, bottom), At(x - wing, bottom), true, true);
                }
                pen.LineTo(At(left + radius, bottom), true, true);
                pen.ArcTo(At(left, bottom - radius), size, 0, false, sweep, true, true);
                pen.LineTo(At(left, top + radius), true, true);
                pen.ArcTo(At(left + radius, top), size, 0, false, sweep, true, true);
            }
            shape.Freeze();
            return shape;
        }

        // Reserve the completion text even if the machine's CJK fallback font is wider.
        internal static DockPanel BubbleHeading(TurnDone item, BubbleMode mode, FontFamily font)
        {
            var heading = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };
            var suffix = Label(TurnDone.Completed, 13, Brushes.White, true);
            suffix.FontFamily = font;
            suffix.TextTrimming = TextTrimming.None;
            DockPanel.SetDock(suffix, Dock.Right);
            heading.Children.Add(suffix);
            var subject = Label(item.Subject(mode), 13, Brushes.White, true);
            subject.FontFamily = font;
            heading.Children.Add(subject);
            return heading;
        }

        void PositionBubble()
        {
            if (current == null || bubble == null || !IsLoaded) return;
            bool detached = detachedArea.HasValue;
            bubble.Topmost = detached || Topmost;
            var area = detachedArea ?? WorkArea();
            var slot = BubbleSlot();
            var x = Left + (slot >= 0 ? Center(Array.IndexOf(order,slot)) : Width / 2);
            var line = BubbleHeading(current, Mode, bubble.FontFamily);
            string provider = slot >= 0 ? slots[slot].Name : current.Source.Length > 20 ? "自定义网关" : Profile.Builtin(current.Source).Name;
            var caption = Label(Mode == BubbleMode.Title && current.Name != null ?
                TurnDone.ShortName(current.Model,32) ?? provider : provider,11,Muted);
            caption.FontFamily = bubble.FontFamily;
            line.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            caption.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double bodyWidth = Math.Min(350,Math.Max(198,Math.Ceiling(Math.Max(line.DesiredSize.Width,caption.DesiredSize.Width)) + 69));
            bubble.Width = bodyWidth + (Vertical ? 7 : 0);
            bubble.Height = Vertical ? 64 : 62;
            bool above = Top-bubble.Height-3 >= area.Top+6;
            bool left = FrameNow.MidX < area.Left+area.Width/2;
            Geometry outline;
            if (detached) {
                var frame = BubblePlacement.AtLeft(BoundsOf(area),bodyWidth);
                bubble.Left = frame.X;
                bubble.Top = frame.Y;
                bubble.Width = bodyWidth = frame.W;
                bubble.Height = frame.H;
                outline = new RectangleGeometry(new Rect(.5,.5,frame.W-1,frame.H-1),18,18);
            } else if (Vertical) {
                double y = Top + (slot < 0 ? Height/2 : RowCenter(Array.IndexOf(order,slot)));
                double sideX = left ? Left+Width+3 : Left-bubble.Width-3;
                double top = Math.Max(area.Top+6,Math.Min(y-32,area.Bottom-70));
                bool shifted = false;
                if (inspector.IsVisible && new Rect(sideX,top,bubble.Width,bubble.Height).IntersectsWith(
                       new Rect(inspector.Left,inspector.Top,inspector.Width,inspector.Height))) {
                    double outside = left ? inspector.Left+inspector.Width+4 : inspector.Left-bubble.Width-4;
                    if (outside >= area.Left+6 && outside+bubble.Width <= area.Right-6) sideX = outside;
                    else {
                        top = inspector.Top+inspector.Height+74 <= area.Bottom
                            ? inspector.Top+inspector.Height+4 : Math.Max(area.Top+6,inspector.Top-68);
                        shifted = true;
                    }
                }
                bubble.Left = Math.Max(area.Left+6,Math.Min(sideX,area.Right-bubble.Width-6));
                bubble.Top = top;
                double? tip = slot < 0 || shifted ? (double?)null : Math.Max(24,Math.Min(40,y-top));
                outline = BubbleOutline(bubble.Height,bubble.Width,true,tip).Clone();
                outline.Transform = new MatrixTransform(new Matrix(0,1,left ? -1 : 1,0,left ? bubble.Width : 0,0));
            } else {
                bubble.Left = Math.Max(area.Left+6,Math.Min(x-bubble.Width/2,area.Right-bubble.Width-6));
                if (inspector.IsVisible && inspector.Top < Top && Top+Height+bubble.Height+9 < area.Bottom) above = false;
                double edge = above ? Top : Top+Height;
                if (inspector.IsVisible && above == (inspector.Top < Top)) edge = above ? inspector.Top : inspector.Top+inspector.Height;
                bubble.Top = Math.Max(area.Top+6,Math.Min(above ? edge-bubble.Height-3 : edge+3,area.Bottom-bubble.Height-6));
                double? pointer = slot < 0 ? (double?)null : Math.Max(25, Math.Min(x - bubble.Left, bubble.Width - 25));
                outline = BubbleOutline(bubble.Width,bubble.Height,above,pointer);
            }
            var canvas = new Canvas();
            var shell = new Path {
                Width = bubble.Width, Height = bubble.Height, Stretch = Stretch.None,
                Data = outline,
                Fill = new SolidColorBrush(Color.FromArgb(232, 22, 28, 36)),
                Stroke = White(88), StrokeThickness = 0.75, StrokeLineJoin = PenLineJoin.Round
            };
            Place(canvas, shell, 0, 0);
            var row = new DockPanel { Width = bodyWidth - 28, Height = 54 };
            var tick = GlyphIcon("check", 12, new SolidColorBrush(Color.FromRgb(23, 41, 31)), 2.2);
            row.Children.Add(new Border { Width=23,Height=23,Background=Mint,CornerRadius=new CornerRadius(11.5),Child=tick,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0) });
            var body = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            body.Children.Add(line);
            body.Children.Add(caption);
            row.Children.Add(body);
            Place(canvas, row, !detached && Vertical && left ? 21 : 14, detached ? 1 : Vertical ? 4.5 : above ? 0 : 7);
            // Keep the clip fixed while the content slides. WPF rejects ClipToBounds on Window.
            bubble.Content = new Border { ClipToBounds = true, Child = canvas };
        }
    }
}
