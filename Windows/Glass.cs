using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace QuotaRings
{
    // 维护单个透明圆角窗口的五层液态玻璃材质、实时壁纸透光采样与动态圆角
    internal sealed class GlassSurface
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        private readonly Window panel;
        private readonly bool detail;
        private readonly double baseRadius;
        private readonly ImageBrush backdropBrush;
        private readonly Border backdropLayer;
        private readonly Border tintLayer;
        private readonly Border sheenLayer;
        private readonly Border innerRimLayer;
        private readonly Border rimLayer;
        private BitmapSource currentBitmap;

        public Dispatcher Dispatcher { get { return panel.Dispatcher; } }

        public GlassSurface(
            Window panel,
            bool detail,
            double baseRadius,
            ImageBrush backdropBrush,
            Border backdropLayer,
            Border tintLayer,
            Border sheenLayer,
            Border innerRimLayer,
            Border rimLayer)
        {
            this.panel = panel;
            this.detail = detail;
            this.baseRadius = baseRadius;
            this.backdropBrush = backdropBrush;
            this.backdropLayer = backdropLayer;
            this.tintLayer = tintLayer;
            this.sheenLayer = sheenLayer;
            this.innerRimLayer = innerRimLayer;
            this.rimLayer = rimLayer;

            panel.Loaded += delegate { UpdateMorphCornerRadius(); UpdateBackdrop(false); };
            panel.LocationChanged += delegate { UpdateBackdrop(false); };
            panel.SizeChanged += delegate { UpdateMorphCornerRadius(); UpdateBackdrop(false); };
            panel.IsVisibleChanged += delegate { if (panel.IsVisible) { UpdateMorphCornerRadius(); UpdateBackdrop(false); } };

            WallpaperBackdrop.RegisterSurface(this);
            UpdateMorphCornerRadius();
            UpdateBackdrop(true);
        }

        private void UpdateMorphCornerRadius()
        {
            if (detail) return;
            double w = double.IsNaN(panel.Width) || panel.Width <= 0 ? panel.ActualWidth : panel.Width;
            double h = double.IsNaN(panel.Height) || panel.Height <= 0 ? panel.ActualHeight : panel.Height;
            if (w <= 0 || h <= 0) return;

            // 横排保持爽利圆角，形变接近方框时随长宽比柔和放大圆角，贴边竖排呈现胶囊半圆
            double ratio = Math.Min(w, h) / Math.Max(w, h);
            double bulge = Math.Max(0, (ratio - 0.5) * 2.0) * Math.Min(w, h) * 0.16;
            double portraitBonus = h > w ? (w < 85 ? 10.0 : 18.0) : 0.0;
            SetCornerRadius(baseRadius + portraitBonus + bulge);
        }

        public void SetCornerRadius(double radius)
        {
            var outer = new CornerRadius(radius);
            var inner = new CornerRadius(Math.Max(0, radius - 1));
            backdropLayer.CornerRadius = outer;
            tintLayer.CornerRadius = outer;
            sheenLayer.CornerRadius = outer;
            rimLayer.CornerRadius = outer;
            innerRimLayer.CornerRadius = inner;
        }

        public void InvalidateBackdrop()
        {
            UpdateBackdrop(true);
        }

        public void UpdateBackdrop(bool forceReload = false)
        {
            try
            {
                RECT rect;
                bool hasRect = false;
                IntPtr hwnd = IntPtr.Zero;
                try { hwnd = new WindowInteropHelper(panel).Handle; }
                catch (Exception) { hwnd = IntPtr.Zero; }

                if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out rect) &&
                    rect.Right > rect.Left && rect.Bottom > rect.Top)
                {
                    hasRect = true;
                }
                else
                {
                    double scaleX = 1.0, scaleY = 1.0;
                    var source = PresentationSource.FromVisual(panel);
                    if (source != null && source.CompositionTarget != null)
                    {
                        scaleX = source.CompositionTarget.TransformToDevice.M11;
                        scaleY = source.CompositionTarget.TransformToDevice.M22;
                    }
                    double dipW = double.IsNaN(panel.Width) || panel.Width <= 0 ? Math.Max(100, panel.ActualWidth) : panel.Width;
                    double dipH = double.IsNaN(panel.Height) || panel.Height <= 0 ? Math.Max(80, panel.ActualHeight) : panel.Height;
                    double dipLeft = double.IsNaN(panel.Left) ? 24 : panel.Left;
                    double dipTop = double.IsNaN(panel.Top) ? 24 : panel.Top;
                    rect = new RECT
                    {
                        Left = (int)Math.Round(dipLeft * scaleX),
                        Top = (int)Math.Round(dipTop * scaleY),
                        Right = (int)Math.Round((dipLeft + dipW) * scaleX),
                        Bottom = (int)Math.Round((dipTop + dipH) * scaleY)
                    };
                    hasRect = rect.Right > rect.Left && rect.Bottom > rect.Top;
                }

                if (!hasRect) return;

                int w = Math.Max(1, rect.Right - rect.Left);
                int h = Math.Max(1, rect.Bottom - rect.Top);
                var screen = System.Windows.Forms.Screen.FromRectangle(
                    new System.Drawing.Rectangle(rect.Left, rect.Top, w, h));
                if (screen == null) screen = System.Windows.Forms.Screen.PrimaryScreen;

                BitmapSource bmp = WallpaperBackdrop.GetForScreen(screen);
                if (bmp != null && (forceReload || !object.ReferenceEquals(currentBitmap, bmp)))
                {
                    currentBitmap = bmp;
                    backdropBrush.ImageSource = bmp;
                }

                var sb = screen != null ? screen.Bounds : new System.Drawing.Rectangle(0, 0, 1920, 1080);
                double sw = Math.Max(1, sb.Width);
                double sh = Math.Max(1, sb.Height);
                double vw = Clamp((double)w / sw, 0.001, 1.0);
                double vh = Clamp((double)h / sh, 0.001, 1.0);
                double vx = Clamp((double)(rect.Left - sb.Left) / sw, 0.0, 1.0 - vw);
                double vy = Clamp((double)(rect.Top - sb.Top) / sh, 0.0, 1.0 - vh);
                backdropBrush.Viewbox = new Rect(vx, vy, vw, vh);
            }
            catch (Exception) { }
        }

        public void SetGlassOpacity(double percent)
        {
            double p = Clamp(percent, 35.0, 95.0) / 100.0;
            backdropLayer.Opacity = detail ? Clamp(p * 0.86, 0.30, 0.84) : Clamp(p, 0.35, 0.95);
            byte a0 = (byte)Math.Round(Clamp((detail ? 192 : 66) * (0.45 + p * 0.85), 32, 232));
            byte a1 = (byte)Math.Round(Clamp((detail ? 208 : 88) * (0.45 + p * 0.85), 42, 240));
            byte a2 = (byte)Math.Round(Clamp((detail ? 218 : 106) * (0.45 + p * 0.85), 52, 246));
            tintLayer.Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(a0, 14, 20, 28), 0),
                new GradientStop(Color.FromArgb(a1, 10, 16, 24), 0.55),
                new GradientStop(Color.FromArgb(a2, 8, 13, 20), 1)
            }, new Point(0, 0), new Point(1, 1));
        }

        private static double Clamp(double value, double min, double max)
        {
            return value < min ? min : (value > max ? max : value);
        }
    }

    static class Glass
    {
        public static Brush White(byte alpha)
        {
            var b = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255));
            b.Freeze();
            return b;
        }

        public static readonly Brush Green = CreateFrozenBrush(59, 219, 99);
        public static readonly Brush Mint = CreateFrozenBrush(90, 232, 148);
        public static readonly Brush Sky = CreateFrozenBrush(56, 189, 248);
        public static readonly Brush Amber = CreateFrozenBrush(245, 183, 49);
        public static readonly Brush Coral = CreateFrozenBrush(255, 91, 82);
        public static readonly Brush Muted = White(184);

        public static Brush HealthBrush(double proportion, bool detail = false)
        {
            return proportion > 0.25 ? (detail ? Mint : Green) :
                proportion > 0.12 ? Amber : Coral;
        }

        public static Brush WeekBrush(double proportion, bool unifiedHealth, bool detail = false)
        {
            if (unifiedHealth) return HealthBrush(proportion, detail);
            return proportion > 0.25 ? Sky :
                proportion > 0.12 ? Amber : Coral;
        }

        private static readonly DropShadowEffect TextShadowEffect = CreateTextShadow();

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static DropShadowEffect CreateTextShadow()
        {
            var effect = new DropShadowEffect
            {
                BlurRadius = 5,
                ShadowDepth = 1,
                Direction = 270,
                Color = Colors.Black,
                Opacity = 0.55
            };
            effect.Freeze();
            return effect;
        }

        public static Effect TextShadow()
        {
            return TextShadowEffect;
        }

        // 统一 16×16 坐标系的纯矢量图标，消除不同字体字符基线偏移造成的圆按钮不居中问题
        public static FrameworkElement GlyphIcon(string kind, double size, Brush ink, double thickness = 1.65)
        {
            var canvas = new Canvas { Width = 16, Height = 16 };
            Action<string, double, bool> addPath = delegate (string data, double t, bool fill)
            {
                canvas.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse(data),
                    Stroke = fill ? null : ink,
                    Fill = fill ? ink : null,
                    StrokeThickness = t,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                });
            };

            switch (kind)
            {
                case "close":
                    addPath("M 4,4 L 12,12 M 12,4 L 4,12", thickness, false);
                    break;
                case "pin":
                {
                    var pinCanvas = new Canvas { Width = 16, Height = 16 };
                    pinCanvas.RenderTransformOrigin = new Point(0.5, 0.5);
                    pinCanvas.RenderTransform = new RotateTransform(45);
                    pinCanvas.Children.Add(new System.Windows.Shapes.Path
                    {
                        Data = Geometry.Parse("M 5.4,2.8 L 10.6,2.8 M 6.4,2.8 L 6.1,6.5 L 4.4,9.1 L 11.6,9.1 L 9.9,6.5 L 9.6,2.8 M 8,9.1 L 8,13.4"),
                        Stroke = ink,
                        StrokeThickness = thickness * 0.9,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        StrokeLineJoin = PenLineJoin.Round
                    });
                    canvas.Children.Add(pinCanvas);
                    break;
                }
                case "back":
                    addPath("M 10.25,3.5 L 5.75,8 L 10.25,12.5", thickness, false);
                    break;
                case "chevron":
                    addPath("M 5.75,3.5 L 10.25,8 L 5.75,12.5", thickness, false);
                    break;
                case "chevron-down":
                    addPath("M 3.5,5.75 L 8,10.25 L 12.5,5.75", thickness, false);
                    break;
                case "refresh":
                    addPath("M 11.77,10.64 A 4.6,4.6 0 1 1 11.25,4.75 M 11.65,2.4 L 11.45,5.15 L 8.7,5.35", thickness * 0.92, false);
                    break;
                case "more":
                {
                    double[] xs = { 3.6, 8.0, 12.4 };
                    foreach (double x in xs)
                    {
                        var dot = new Ellipse { Width = 2.3, Height = 2.3, Fill = ink };
                        Canvas.SetLeft(dot, x - 1.15);
                        Canvas.SetTop(dot, 8.0 - 1.15);
                        canvas.Children.Add(dot);
                    }
                    break;
                }
                case "trend":
                    addPath("M 2.5,11.5 L 6,7 L 9.5,9.5 L 13.5,4.5", thickness, false);
                    break;
                case "check":
                    addPath("M 3.2,8.4 L 6.6,11.6 L 12.8,4.6", thickness, false);
                    break;
                case "qr":
                    addPath("M 2.5,2.5 H 7 V 7 H 2.5 Z M 9,2.5 H 13.5 V 7 H 9 Z M 2.5,9 H 7 V 13.5 H 2.5 Z", thickness * 0.85, false);
                    addPath("M 4.1,4.1 H 5.4 V 5.4 H 4.1 Z M 10.6,4.1 H 11.9 V 5.4 H 10.6 Z M 4.1,10.6 H 5.4 V 11.9 H 4.1 Z M 9,9 H 10.8 V 10.8 H 9 Z M 11.7,11.7 H 13.5 V 13.5 H 11.7 Z", 0, true);
                    break;
                case "sync":
                    addPath("M 11.8,5.6 A 4.6,4.6 0 0 0 4.2,5.6 M 4.2,10.4 A 4.6,4.6 0 0 0 11.8,10.4 M 11.9,3.4 L 12.0,5.8 L 9.6,5.9 M 4.1,12.6 L 4.0,10.2 L 6.4,10.1", thickness * 0.9, false);
                    break;
                case "settings":
                    addPath("M 2.5,4.2 H 13.5 M 2.5,8 H 13.5 M 2.5,11.8 H 13.5", thickness * 0.85, false);
                    addPath("M 5.6,4.2 A 1.3,1.3 0 1 1 5.59,4.2 Z M 10.6,8 A 1.3,1.3 0 1 1 10.59,8 Z M 6.6,11.8 A 1.3,1.3 0 1 1 6.59,11.8 Z", 0, true);
                    break;
                case "bill":
                    addPath("M 4,2.5 H 12 V 13.5 L 10.5,12.4 L 9,13.5 L 7,12.4 L 5.5,13.5 L 4,12.4 Z", thickness * 0.85, false);
                    addPath("M 6,6 H 10 M 6,8.8 H 9.2", thickness * 0.85, false);
                    break;
            }

            return new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = canvas
            };
        }

        public static GlassSurface Attach(Window panel, UIElement body, bool detail, double radius = 24)
        {
            panel.WindowStyle = WindowStyle.None;
            panel.ResizeMode = ResizeMode.NoResize;
            panel.AllowsTransparency = true;
            panel.Background = Brushes.Transparent;
            panel.Foreground = Brushes.White;
            panel.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");

            var outerCorner = new CornerRadius(radius);
            var innerCorner = new CornerRadius(Math.Max(0, radius - 1));
            var layer = new Grid();

            // 1. 壁纸实时模糊透光底层
            var backdropBrush = new ImageBrush
            {
                Stretch = Stretch.Fill,
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox
            };
            var backdropLayer = new Border
            {
                CornerRadius = outerCorner,
                Background = backdropBrush,
                Opacity = detail ? 0.62 : 0.72,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(backdropLayer, BitmapScalingMode.HighQuality);
            layer.Children.Add(backdropLayer);

            // 2. 深色冷调微熏玻璃着色层
            var tintLayer = new Border
            {
                CornerRadius = outerCorner,
                IsHitTestVisible = false,
                Background = new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop(detail ? Color.FromArgb(192, 16, 22, 30) : Color.FromArgb(54, 12, 20, 30), 0),
                    new GradientStop(detail ? Color.FromArgb(208, 12, 17, 24) : Color.FromArgb(72, 10, 16, 25), 0.55),
                    new GradientStop(detail ? Color.FromArgb(218, 10, 14, 20) : Color.FromArgb(86, 8, 14, 22), 1)
                }, new Point(0, 0), new Point(1, 1))
            };
            layer.Children.Add(tintLayer);

            // 3. 弧面顶光折光层
            var sheenLayer = new Border
            {
                CornerRadius = outerCorner,
                IsHitTestVisible = false,
                Background = detail
                    ? new LinearGradientBrush(new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(24, 255, 255, 255), 0),
                        new GradientStop(Colors.Transparent, 0.5),
                        new GradientStop(Color.FromArgb(10, 255, 255, 255), 1)
                    }, 32)
                    : new LinearGradientBrush(new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(46, 255, 255, 255), 0),
                        new GradientStop(Color.FromArgb(14, 255, 255, 255), 0.28),
                        new GradientStop(Colors.Transparent, 0.62),
                        new GradientStop(Color.FromArgb(18, 255, 255, 255), 1)
                    }, 32)
            };
            layer.Children.Add(sheenLayer);

            // 4. 内容承载层
            layer.Children.Add(body);

            // 5. 液态玻璃双层高光描边
            var innerRimLayer = new Border
            {
                IsHitTestVisible = false,
                Margin = new Thickness(1),
                CornerRadius = innerCorner,
                BorderThickness = new Thickness(0.75),
                BorderBrush = White(detail ? (byte)20 : (byte)32)
            };
            layer.Children.Add(innerRimLayer);

            var rimLayer = new Border
            {
                IsHitTestVisible = false,
                CornerRadius = outerCorner,
                BorderThickness = new Thickness(1),
                BorderBrush = new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(detail ? (byte)116 : (byte)168, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(detail ? (byte)44 : (byte)72, 255, 255, 255), 0.24),
                    new GradientStop(Color.FromArgb(detail ? (byte)24 : (byte)42, 255, 255, 255), 0.62),
                    new GradientStop(Color.FromArgb(detail ? (byte)78 : (byte)126, 255, 255, 255), 1)
                }, 68)
            };
            layer.Children.Add(rimLayer);

            panel.Content = layer;
            return new GlassSurface(panel, detail, radius, backdropBrush, backdropLayer, tintLayer, sheenLayer, innerRimLayer, rimLayer);
        }

        static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);

        static Point Polar(double cx, double cy, double r, double deg)
        {
            double rad = (deg - 90.0) * Math.PI / 180.0;
            return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
        }

        static UIElement ArcElement(double cx, double cy, double r, double startDeg, double sweepDeg, Brush stroke, double thickness, double opacity = 1.0)
        {
            if (sweepDeg >= 359.5)
            {
                double d = r * 2.0 + thickness;
                var el = new Ellipse
                {
                    Width = d,
                    Height = d,
                    Stroke = stroke,
                    StrokeThickness = thickness,
                    Opacity = opacity
                };
                Canvas.SetLeft(el, cx - d / 2.0);
                Canvas.SetTop(el, cy - d / 2.0);
                return el;
            }
            var start = Polar(cx, cy, r, startDeg);
            var end = Polar(cx, cy, r, startDeg + sweepDeg);
            var fig = new PathFigure { StartPoint = start, IsClosed = false };
            fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, sweepDeg > 180.0, SweepDirection.Clockwise, true));
            var geo = new PathGeometry();
            geo.Figures.Add(fig);
            return new System.Windows.Shapes.Path
            {
                Data = geo,
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Opacity = opacity
            };
        }

        public static Grid Dial(double size, double stroke, double proportion, bool detail = false)
        {
            var dial = new Grid { Width = size, Height = size };
            dial.Children.Add(new Ellipse { Stroke = White(detail ? (byte)54 : (byte)46), StrokeThickness = stroke });
            proportion = Clamp01(proportion);
            if (proportion <= 0) return dial;
            var brush = HealthBrush(proportion, detail);
            if (proportion >= 1)
            {
                dial.Children.Add(new Ellipse { Stroke = brush, StrokeThickness = stroke });
                return dial;
            }
            var r = (size - stroke) / 2;
            var angle = 2 * Math.PI * proportion;
            var end = new Point(size / 2 + r * Math.Sin(angle), size / 2 - r * Math.Cos(angle));
            var path = new PathFigure { StartPoint = new Point(size / 2, stroke / 2) };
            path.Segments.Add(new ArcSegment(end, new Size(r, r), 0, proportion > .5, SweepDirection.Clockwise, true));
            var geometry = new PathGeometry();
            geometry.Figures.Add(path);
            dial.Children.Add(new System.Windows.Shapes.Path
            {
                Data = geometry,
                Stroke = brush,
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            return dial;
        }

        // 同心内外双环渲染器：支持方案 A（双色健身）、B（统一健康）、C（开放仪表盘）、D（5 段刻度外环）
        public static Grid DualDial(double size, double outerStroke, double innerStroke, double gap,
            double fiveHourRatio, double weeklyRatio, string styleCode, bool compact = false, bool detail = false)
        {
            var dial = new Grid { Width = size, Height = size };
            var canvas = new Canvas { Width = size, Height = size };
            dial.Children.Add(canvas);

            double cx = size / 2.0;
            double cy = size / 2.0;
            double p5 = Clamp01(fiveHourRatio);
            double pW = Clamp01(weeklyRatio);
            string st = string.IsNullOrEmpty(styleCode) ? "A" : styleCode.ToUpperInvariant();

            Brush trackOuter = White(detail ? (byte)48 : (byte)44);
            Brush trackInner = White(detail ? (byte)34 : (byte)30);

            if (st == "B")
            {
                double eq = (outerStroke + innerStroke) * 0.5;
                double rOut = size / 2.0 - eq / 2.0 - 0.5;
                double rIn = Math.Max(4.0, rOut - eq - gap);
                canvas.Children.Add(ArcElement(cx, cy, rOut, 0, 360, trackOuter, eq));
                canvas.Children.Add(ArcElement(cx, cy, rIn, 0, 360, trackInner, eq));
                if (pW > 0.004)
                    canvas.Children.Add(ArcElement(cx, cy, rOut, 0, 360.0 * pW, HealthBrush(pW, detail), eq, 0.64));
                if (p5 > 0.004)
                    canvas.Children.Add(ArcElement(cx, cy, rIn, 0, 360.0 * p5, HealthBrush(p5, detail), eq, 1.0));
                if (p5 > 0.02 && p5 < 0.99)
                {
                    var tip = Polar(cx, cy, rIn, 360.0 * p5);
                    double dotR = compact ? 1.7 : (detail ? 3.0 : 2.2);
                    var dot = new Ellipse { Width = dotR * 2, Height = dotR * 2, Fill = Brushes.White };
                    Canvas.SetLeft(dot, tip.X - dotR);
                    Canvas.SetTop(dot, tip.Y - dotR);
                    canvas.Children.Add(dot);
                }
                return dial;
            }

            double rOutStd = size / 2.0 - outerStroke / 2.0 - 0.5;
            double rInStd = Math.Max(4.0, rOutStd - outerStroke / 2.0 - gap - innerStroke / 2.0);
            Brush c5 = HealthBrush(p5, detail);
            Brush cW = WeekBrush(pW, false, detail);

            if (st == "C")
            {
                const double start = 234.0;
                const double span = 252.0;
                canvas.Children.Add(ArcElement(cx, cy, rOutStd, start, span, trackOuter, outerStroke));
                canvas.Children.Add(ArcElement(cx, cy, rInStd, start, span, trackInner, innerStroke));
                if (p5 > 0.004) canvas.Children.Add(ArcElement(cx, cy, rOutStd, start, span * p5, c5, outerStroke));
                if (pW > 0.004) canvas.Children.Add(ArcElement(cx, cy, rInStd, start, span * pW, cW, innerStroke));
                if (!compact)
                {
                    var tag = new TextBlock
                    {
                        Text = "5H·周",
                        FontSize = detail ? 10.5 : 7.8,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = White(228),
                        Width = size,
                        TextAlignment = TextAlignment.Center
                    };
                    Canvas.SetLeft(tag, 0);
                    Canvas.SetTop(tag, size - (detail ? 15.5 : 10.8));
                    canvas.Children.Add(tag);
                }
                return dial;
            }

            if (st == "D")
            {
                const int segs = 5;
                const double gapDeg = 10.0;
                const double segSpan = (360.0 - segs * gapDeg) / segs;
                for (int k = 0; k < segs; k++)
                {
                    double sDeg = k * (segSpan + gapDeg) + gapDeg / 2.0;
                    canvas.Children.Add(ArcElement(cx, cy, rOutStd, sDeg, segSpan, trackOuter, outerStroke));
                    double fill = Clamp01((p5 * 100.0 - k * 20.0) / 20.0);
                    if (fill > 0.02)
                        canvas.Children.Add(ArcElement(cx, cy, rOutStd, sDeg, segSpan * fill, c5, outerStroke));
                }
                canvas.Children.Add(ArcElement(cx, cy, rInStd, 0, 360, trackInner, innerStroke));
                if (pW > 0.004) canvas.Children.Add(ArcElement(cx, cy, rInStd, 0, 360.0 * pW, cW, innerStroke));
                return dial;
            }

            // Default: Scheme A (Apple Watch 双色同心健身环)
            canvas.Children.Add(ArcElement(cx, cy, rOutStd, 0, 360, trackOuter, outerStroke));
            canvas.Children.Add(ArcElement(cx, cy, rInStd, 0, 360, trackInner, innerStroke));
            if (p5 > 0.004) canvas.Children.Add(ArcElement(cx, cy, rOutStd, 0, 360.0 * p5, c5, outerStroke));
            if (pW > 0.004) canvas.Children.Add(ArcElement(cx, cy, rInStd, 0, 360.0 * pW, cW, innerStroke));
            return dial;
        }

        static Geometry Blossom()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("OpenAI-Blossom.svg"))
            using (var reader = new StreamReader(stream))
            {
                var path = Regex.Match(reader.ReadToEnd(), " d=\"([^\"]+)\"").Groups[1].Value;
                var geometry = Geometry.Parse("F1 " + path);
                geometry.Freeze();
                return geometry;
            }
        }

        static readonly Lazy<Geometry> OpenAI = new Lazy<Geometry>(Blossom);

        public static FrameworkElement Mark(string name)
        {
            var ink = White(246);
            var visual = new DrawingGroup();
            using (var dc = visual.Open())
            {
                var line = new Pen(ink, 2.55) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 36, 36));
                dc.PushTransform(new TranslateTransform(18, 18));
                switch (name)
                {
                    case "codex":
                        dc.PushTransform(new ScaleTransform(64.5 / 716, 64.5 / 716));
                        dc.PushTransform(new TranslateTransform(-358, -358));
                        dc.DrawGeometry(ink, null, OpenAI.Value);
                        dc.Pop(); dc.Pop();
                        break;
                    case "gemini":
                        dc.DrawGeometry(ink, null, Geometry.Parse("M0,-14.1 C1.875,-5.25 5.25,-1.875 14.1,0 C5.25,1.875 1.875,5.25 0,14.1 C-1.875,5.25 -5.25,1.875 -14.1,0 C-5.25,-1.875 -1.875,-5.25 0,-14.1Z"));
                        break;
                    case "partner":
                    case "claude":
                        line.Thickness = 2.775;
                        for (int i = 0; i < 12; i++)
                        {
                            dc.PushTransform(new RotateTransform(i * 30));
                            dc.DrawLine(line, new Point(), new Point(i % 3 == 0 ? 1.95 : .3, i % 2 == 0 ? -12.15 : -10.8));
                            dc.Pop();
                        }
                        break;
                    case "deepseek":
                        foreach (int y in new[] { -6, 0, 6 })
                        {
                            dc.PushTransform(new TranslateTransform(0, y));
                            dc.DrawGeometry(null, line, Geometry.Parse("M-12,0 Q-9,-4 -6,0 T0,0 T6,0 T12,0"));
                            dc.Pop();
                        }
                        break;
                    case "openrouter":
                        dc.DrawGeometry(null, line, Geometry.Parse("M-12,0 H-6 C0,0 0,-8 6,-8 H12 M-6,0 C0,0 0,8 6,8 H12 M8,-12 L12,-8 8,-4 M8,4 L12,8 8,12"));
                        break;
                    case "clock":
                        dc.DrawEllipse(null, line, new Point(0, 1), 10, 10);
                        dc.DrawGeometry(null, line, Geometry.Parse("M-3,-13 H3 M0,-5 V1 L4,4"));
                        break;
                    case "add":
                        dc.DrawGeometry(null, line, Geometry.Parse("M-7.5,0 H7.5 M0,-7.5 V7.5"));
                        break;
                    default:
                        dc.DrawGeometry(null, line, Geometry.Parse("M0,-9 L-9.3,7.05 9.3,7.05 Z"));
                        foreach (var pt in new[] { new Point(0, -9), new Point(-9.3, 7.05), new Point(9.3, 7.05) })
                            dc.DrawEllipse(ink, null, pt, 4.2, 4.2);
                        break;
                }
                dc.Pop();
            }
            return new Image { Width = 36, Height = 36, Source = new DrawingImage(visual) };
        }
    }
}
