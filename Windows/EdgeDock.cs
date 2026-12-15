using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace QuotaRings
{
    partial class Widget
    {
        SnapEdge docked;
        SnapRect dragOrigin, dragArea, targetFrame;
        EdgeSnap.Pull? attraction;
        Point pointerDown;
        bool reordering, tracking, bypassed, animatingFrame;
        double portrait;
        readonly DispatcherTimer fold = new DispatcherTimer(DispatcherPriority.Render) {
            Interval = TimeSpan.FromMilliseconds(12)
        };
        readonly Stopwatch animation = new Stopwatch();
        SnapRect initialFrame;
        double initialPortrait, duration;
        SnapEdge contactEdge;
        double strength;
        Window film;
        bool Vertical => portrait >= .5;
        bool SnapEnabled => options.SnapEnabled != false;
        SnapRect FrameNow => new SnapRect(Left,Top,Width,Height);
        static SnapRect BoundsOf(Rect r) => new SnapRect(r.X,r.Y,r.Width,r.Height);
        double RowCenter(int row) => (row + .5)*Height/4 - (options.Compact ? 7.5 : 11.25);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);

        void ApplyDesktopLevel()
        {
            if (!IsVisible || demo) return;
            var handle = new WindowInteropHelper(this).Handle;
            const int noActivate = 0x08000000;
            int style = GetStyle(handle,-20);
            SetStyle(handle,-20, Topmost ? style & ~noActivate : style | noActivate);
            // Leave ordinary apps in front. Keep detail and notification windows independent.
            if (!Topmost) SetWindowPos(handle,new IntPtr(1),0,0,0,0,0x0013);
        }

        void SetupDock()
        {
            if (double.IsNaN(Left) || double.IsNaN(Top)) {
                var origin = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(PointToScreen(new Point()));
                Left = origin.X; Top = origin.Y;
            }
            fold.Tick += AnimateFrame;
            if (!options.SnapEnabled.HasValue && options.Left.HasValue)
                docked = EdgeSnap.Attract(FrameNow,BoundsOf(WorkArea()),SnapEdge.None,true).Candidate;
            MoveTo(docked,false);
            ApplyDesktopLevel();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
            SystemParameters.StaticPropertyChanged += ParametersChanged;
            Closed += delegate {
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
                SystemParameters.StaticPropertyChanged -= ParametersChanged;
                fold.Stop();
            };
        }

        void ParametersChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "WorkArea") DisplayChanged(sender,e);
        }

        void DisplayChanged(object sender, EventArgs args)
        {
            Dispatcher.BeginInvoke(new Action(() => {
                if (!IsVisible || tracking) return;
                FinishAnimation();
                MoveTo(docked,false);
            }));
        }

        void ToggleSnap()
        {
            FinishAnimation();
            options.SnapEnabled = !SnapEnabled;
            MoveTo(EdgeSnap.Attract(FrameNow, BoundsOf(WorkArea()), docked, SnapEnabled).Candidate,true);
        }

        MenuItem EdgeMenu()
        {
            var menu = new MenuItem { Header = "贴边位置" };
            var labels = new[] { "自由放置 · 横排", "左侧 · 竖排", "右侧 · 竖排", "顶部 · 横排", "底部 · 横排" };
            foreach (SnapEdge edge in Enum.GetValues(typeof(SnapEdge))) {
                var item = new MenuItem { Header = labels[(int)edge], IsChecked = docked == edge };
                item.Click += delegate {
                    FinishAnimation();
                    if (edge != SnapEdge.None) options.SnapEnabled = true;
                    MoveTo(edge,true);
                };
                menu.Items.Add(item);
            }
            return menu;
        }

        Point Pointer() {
            var p = System.Windows.Forms.Cursor.Position;
            return PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(new Point(p.X,p.Y));
        }

        void PullCard()
        {
            var cursor = System.Windows.Forms.Cursor.Position;
            var screen = Screen.FromPoint(cursor);
            var transform = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            var pointer = transform.Transform(new Point(cursor.X,cursor.Y));
            var delta = pointer-pointerDown;
            var raw = new SnapRect(dragOrigin.X+delta.X,dragOrigin.Y+delta.Y,Width,Height);
            var work = screen.WorkingArea;
            var area = BoundsOf(new Rect(transform.Transform(new Point(work.Left,work.Top)),
                                         transform.Transform(new Point(work.Right,work.Bottom))));
            var last = !attraction.HasValue ? docked :
                (dragArea.Equals(area) ? attraction.Value.Candidate : SnapEdge.None);
            dragArea = area;
            bypassed = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
            var next = EdgeSnap.Attract(raw,area,last,SnapEnabled && !bypassed);
            attraction = next;
            bool spanning = false;
            foreach (var other in Screen.AllScreens) {
                if (other.DeviceName == screen.DeviceName) continue;
                var bounds = other.Bounds;
                var neighbor = new Rect(transform.Transform(new Point(bounds.Left,bounds.Top)),
                                        transform.Transform(new Point(bounds.Right,bounds.Bottom)));
                if (neighbor.IntersectsWith(new Rect(raw.X+7,raw.Y+7,raw.W-14,raw.H-14))) { spanning=true; break; }
            }
            var frame = spanning ? raw : next.Frame;
            if (!spanning)
            {
                Point clamped = ClampOuterScreenEdges(frame.X, frame.Y, frame.W, frame.H, screen, transform);
                frame.X = clamped.X;
                frame.Y = clamped.Y;
            }
            Left = frame.X; Top = frame.Y;
            cardGlass?.UpdateBackdrop();
            ShowContact(next.Edge,spanning ? 0 : next.Tension);
        }

        // 当不存在相邻显示器时对屏幕外边缘实施硬拦截，保留双屏跨屏拖动能力的同时防止悬浮窗拖飞出界
        Point ClampOuterScreenEdges(double targetLeft, double targetTop, double w, double h, Screen curScreen, Matrix transform)
        {
            var curWork = curScreen.WorkingArea;
            Rect curRect = new Rect(transform.Transform(new Point(curWork.Left, curWork.Top)),
                                    transform.Transform(new Point(curWork.Right, curWork.Bottom)));
            bool hasLeft = false, hasRight = false, hasTop = false, hasBottom = false;
            foreach (var other in Screen.AllScreens)
            {
                if (other.DeviceName == curScreen.DeviceName) continue;
                var ow = other.WorkingArea;
                Rect otherRect = new Rect(transform.Transform(new Point(ow.Left, ow.Top)),
                                          transform.Transform(new Point(ow.Right, ow.Bottom)));
                bool overlapY = Math.Min(curRect.Bottom, otherRect.Bottom) - Math.Max(curRect.Top, otherRect.Top) > 10;
                bool overlapX = Math.Min(curRect.Right, otherRect.Right) - Math.Max(curRect.Left, otherRect.Left) > 10;
                if (overlapY && Math.Abs(otherRect.Right - curRect.Left) <= 24) hasLeft = true;
                if (overlapY && Math.Abs(otherRect.Left - curRect.Right) <= 24) hasRight = true;
                if (overlapX && Math.Abs(otherRect.Bottom - curRect.Top) <= 24) hasTop = true;
                if (overlapX && Math.Abs(otherRect.Top - curRect.Bottom) <= 24) hasBottom = true;
            }
            const double pad = 2;
            double x = targetLeft;
            double y = targetTop;
            if (!hasLeft) x = Math.Max(curRect.Left + pad, x);
            if (!hasRight) x = Math.Min(curRect.Right - w - pad, x);
            if (!hasTop) y = Math.Max(curRect.Top + pad, y);
            if (!hasBottom) y = Math.Min(curRect.Bottom - h - pad, y);
            return new Point(x, y);
        }

        internal Point ClampDragPositionForTest(double targetLeft, double targetTop, int physX, int physY)
        {
            var source = PresentationSource.FromVisual(this);
            var transform = source?.CompositionTarget != null ? source.CompositionTarget.TransformFromDevice : Matrix.Identity;
            var screen = Screen.FromPoint(new System.Drawing.Point(physX, physY));
            return ClampOuterScreenEdges(targetLeft, targetTop, Width, Height, screen, transform);
        }

        void MoveTo(SnapEdge edge, bool animate)
        {
            initialFrame = FrameNow;
            initialPortrait = portrait;
            contactEdge = attraction?.Edge ?? SnapEdge.None;
            strength = attraction?.Tension ?? 0;
            dragArea = attraction.HasValue ? dragArea : BoundsOf(WorkArea());
            var raw = attraction?.Frame ?? initialFrame;
            attraction = null;
            targetFrame = EdgeSnap.Place(raw,edge,dragArea,options.Compact,SnapEnabled && !bypassed ? docked : SnapEdge.None);
            bypassed = false;
            docked = edge;
            duration = (Vertical == EdgeSnap.Side(edge)) ? .30 : .41;
            if (!animate || !SystemParameters.ClientAreaAnimation || initialFrame.Equals(targetFrame)) {
                ApplyFrame(targetFrame,EdgeSnap.Side(docked) ? 1 : 0,true);
                return;
            }
            animation.Restart();
            fold.Start();
        }

        void AnimateFrame(object sender, EventArgs args)
        {
            if (animatingFrame) return;
            bool finished = false;
            animatingFrame = true;
            try
            {
                double t = animation.Elapsed.TotalSeconds/duration;
                if (t >= 1)
                {
                    finished = true;
                }
                else
                {
                    var frame = EdgeSnap.Tween(initialFrame,targetFrame,docked,t);
                    ApplyFrame(frame,EdgeSnap.Mix(initialPortrait,EdgeSnap.Side(docked) ? 1 : 0,EdgeSnap.Smooth(t/.74)),false);
                    double flash = docked == SnapEdge.None ? strength*(1-t) :
                        Math.Min(1,strength+5*t)*(1-EdgeSnap.Smooth((t-.32)/.68));
                    ShowContact(docked == SnapEdge.None ? contactEdge : docked,flash);
                }
            }
            finally
            {
                animatingFrame = false;
            }
            if (finished) FinishAnimation();
        }

        void FinishAnimation()
        {
            if (!fold.IsEnabled) return;
            fold.Stop();
            animation.Stop();
            ApplyFrame(targetFrame,EdgeSnap.Side(docked) ? 1 : 0,true);
        }

        void ApplyFrame(SnapRect frame, double progress, bool final)
        {
            bool redraw = final || progress != portrait || Width != frame.W || Height != frame.H;
            portrait = progress;
            Width = frame.W; Height = frame.H; Left = frame.X; Top = frame.Y;
            if (redraw) Draw(false);
            cardGlass?.UpdateBackdrop();
            Reposition();
            if (!final) return;
            film?.Hide();
            SaveView();
        }

        // Short lived glass bridge. Each curve runs from the screen edge into a narrow neck.
        void ShowContact(SnapEdge edge,double amount)
        {
            var frame = FrameNow;
            double gap = frame.Gap(edge,dragArea);
            if (fullscreen || amount < .015 || gap <= 0 || gap >= 68 || !SystemParameters.ClientAreaAnimation) {
                film?.Hide();
                return;
            }
            if (film == null) {
                film = new Window { WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,
                    ShowActivated=false,ShowInTaskbar=false,Focusable=false,IsHitTestVisible=false,Owner=this,
                    ResizeMode=ResizeMode.NoResize };
                film.SourceInitialized += delegate {
                    var handle = new WindowInteropHelper(film).Handle;
                    SetStyle(handle,-20,GetStyle(handle,-20) | 0x20 | 0x08000000 | 0x80);
                };
            }
            bool side = EdgeSnap.Side(edge);
            double d = gap+1, h = Math.Min(54,(side ? frame.H : frame.W)*.36);
            film.Width = side ? d : h*2;
            film.Height = side ? h*2 : d;
            film.Left = !side ? frame.MidX-h : edge == SnapEdge.Left ? dragArea.X : frame.Right-1;
            film.Top = side ? frame.MidY-h : edge == SnapEdge.Top ? dragArea.Y : frame.Bottom-1;
            double outer=h*(.34+.63*amount), inner=.86*outer, neck=h*(.035+.31*amount);
            Point At(double x, double y) => side ? new Point(edge == SnapEdge.Left ? x : d-x,h+y)
                : new Point(h+y,edge == SnapEdge.Top ? x : d-x);
            var shape = new StreamGeometry();
            using (var pen = shape.Open()) {
                pen.BeginFigure(At(0,-outer),true,false);
                pen.BezierTo(At(0,-neck),At(d*.19,-neck),At(d*.45,-neck),true,true);
                pen.BezierTo(At(d*.80,-neck),At(d,-neck),At(d,-inner),true,true);
                pen.LineTo(At(d,inner),false,false);
                pen.BezierTo(At(d,neck),At(d*.80,neck),At(d*.45,neck),true,true);
                pen.BezierTo(At(.19*d,neck),At(0,neck),At(0,outer),true,true);
            }
            shape.Freeze();
            film.Content = new System.Windows.Shapes.Path { Data=shape, Stretch=Stretch.None, Stroke=Glass.White(173), StrokeThickness=1,
                Fill=new LinearGradientBrush(new GradientStopCollection {
                    new GradientStop(Color.FromArgb(128,255,255,255),0), new GradientStop(Color.FromArgb(136,184,184,184),.36),
                    new GradientStop(Color.FromArgb(125,47,47,47),.65), new GradientStop(Color.FromArgb(140,255,255,255),1)
                },side ? 60 : 30) };
            film.Opacity=amount;
            if (!film.IsVisible) film.Show();
        }
    }
}
