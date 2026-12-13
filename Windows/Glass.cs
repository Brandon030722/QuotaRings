using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QuotaRings
{
    static class Glass
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Accent { public int State, Flags, Tint, Animation; }
        [StructLayout(LayoutKind.Sequential)]
        struct Composition { public int Attribute; public IntPtr Data; public int Size; }

        [DllImport("user32.dll")]
        static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref Composition policy);
        [DllImport("gdi32.dll")]
        static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr handle);
        [DllImport("user32.dll")]
        static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool repaint);

        static bool Frost(IntPtr hwnd)
        {
            if (SystemParameters.HighContrast || RenderCapability.Tier == 0) return false;
            var attr = new Composition { Attribute = 19, Size = Marshal.SizeOf(typeof(Accent)) };
            attr.Data = Marshal.AllocHGlobal(attr.Size);
            try
            {
                // Layered WPF windows use the compositor accent policy. Older builds only support blur.
                foreach (var state in new[] { 4, 3 })
                {
                    var policy = new Accent { State = state, Flags = 2, Tint = 0x44333333 };
                    Marshal.StructureToPtr(policy, attr.Data, false);
                    if (SetWindowCompositionAttribute(hwnd, ref attr) != 0) return true;
                }
                return false;
            }
            catch (EntryPointNotFoundException) { return false; }
            finally { Marshal.FreeHGlobal(attr.Data); }
        }

        static void Round(Window panel, double radius)
        {
            var hwnd = new WindowInteropHelper(panel).Handle;
            var source = HwndSource.FromHwnd(hwnd);
            if (source == null || source.CompositionTarget == null) return;
            var scale = source.CompositionTarget.TransformToDevice;
            int diameter = (int)Math.Round(radius * 2 * scale.M11);
            var region = CreateRoundRectRgn(0, 0, (int)Math.Round(panel.Width * scale.M11) + 1,
                (int)Math.Round(panel.Height * scale.M22) + 1, diameter, diameter);
            if (region != IntPtr.Zero && SetWindowRgn(hwnd, region, true) == 0) DeleteObject(region);
        }

        public static Brush White(byte alpha) => new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255));
        public static readonly Brush Green = new SolidColorBrush(Color.FromRgb(59, 219, 99));
        public static readonly Brush Mint = new SolidColorBrush(Color.FromRgb(90, 232, 148));
        public static readonly Brush Muted = White(176);

        public static void Attach(Window panel, UIElement body, bool detail)
        {
            const double radius = 21;
            panel.WindowStyle = WindowStyle.None;
            panel.ResizeMode = ResizeMode.NoResize;
            panel.AllowsTransparency = true;
            panel.Background = Brushes.Transparent;
            panel.Foreground = Brushes.White;
            panel.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            var layer = new Grid();
            var basePlate = new Border { CornerRadius = new CornerRadius(radius) };
            layer.Children.Add(basePlate);
            layer.Children.Add(new Border {
                CornerRadius = new CornerRadius(radius),
                Background = new LinearGradientBrush(new GradientStopCollection {
                    new GradientStop(Color.FromArgb(8,255,255,255), 0),
                    new GradientStop(Colors.Transparent, .55),
                    new GradientStop(Color.FromArgb(5,255,255,255), 1)
                }, 38)
            });
            layer.Children.Add(body);
            layer.Children.Add(new Border {
                IsHitTestVisible = false, CornerRadius = new CornerRadius(radius),
                BorderThickness = new Thickness(1),
                BorderBrush = new LinearGradientBrush(new GradientStopCollection {
                    new GradientStop(Color.FromArgb(96,255,255,255), 0),
                    new GradientStop(Color.FromArgb(38,255,255,255), .16),
                    new GradientStop(Color.FromArgb(12,255,255,255), .56),
                    new GradientStop(Color.FromArgb(63,255,255,255), 1)
                }, 70)
            });
            panel.Content = layer;
            panel.SourceInitialized += delegate {
                bool frosted = Frost(new WindowInteropHelper(panel).Handle);
                basePlate.Background = new SolidColorBrush(detail
                    ? Color.FromArgb((byte)(frosted ? 200 : 244), 59, 60, 62)
                    : frosted ? Color.FromArgb(151, 102, 104, 106) : Color.FromArgb(239, 105, 107, 109));
                Round(panel, radius);
            };
            double currentRadius = radius;
            panel.SizeChanged += delegate {
                if (!detail) {
                    double ratio = Math.Min(panel.Width,panel.Height) / Math.Max(panel.Width,panel.Height);
                    double t = Math.Max(0,(ratio-.5)*2);
                    currentRadius = radius + t*Math.Min(panel.Width,panel.Height)*.16;
                    foreach (var child in layer.Children)
                        if (child is Border border) border.CornerRadius = new CornerRadius(currentRadius);
                }
                if (panel.IsLoaded) Round(panel,currentRadius);
            };
            panel.DpiChanged += delegate { panel.Dispatcher.BeginInvoke(new Action(() => Round(panel,currentRadius))); };
        }

        public static Grid Dial(double size, double stroke, double proportion, bool detail = false)
        {
            var dial = new Grid { Width = size, Height = size };
            dial.Children.Add(new Ellipse { Stroke = White(detail ? (byte)49 : (byte)32), StrokeThickness = stroke });
            if (proportion <= 0) return dial;
            var brush = proportion > .2 ? (detail ? Mint : Green) :
                proportion > .1 ? Brushes.Gold : Brushes.Tomato;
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
            dial.Children.Add(new System.Windows.Shapes.Path {
                Data = geometry, Stroke = brush, StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            });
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
            var ink = White(244);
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
