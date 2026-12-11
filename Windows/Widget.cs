using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;

namespace QuotaRings
{
    class Widget : Window
    {
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(85, 229, 139));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(196, 199, 202));
        static readonly Brush Track = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));
        readonly StackPanel rings = new StackPanel { Orientation = Orientation.Horizontal };
        readonly StackPanel content = new StackPanel();
        readonly Profile[] slots;
        readonly Archive[] values = new Archive[4];
        readonly string[] notices = new string[4];
        readonly long[] next = new long[4];
        readonly bool[] updating = new bool[4];
        readonly DispatcherTimer timer = new DispatcherTimer();
        int selected = -1;
        string date;
        bool trend;
        int range = 24;

        public Widget(bool demo)
        {
            Title = "Quota Rings";
            Width = 428;
            Height = 128;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            Foreground = Brushes.White;
            var body = new StackPanel();
            rings.Height = 128;
            rings.HorizontalAlignment = HorizontalAlignment.Center;
            body.Children.Add(rings);
            content.Margin = new Thickness(20, 0, 20, 15);
            body.Children.Add(content);
            Content = new Border {
                CornerRadius = new CornerRadius(24), ClipToBounds = true,
                BorderThickness = new Thickness(1), BorderBrush = Track, Child = body,
                Background = new LinearGradientBrush(Color.FromArgb(244, 69, 73, 78), Color.FromArgb(242, 31, 34, 38), 74)
            };
            var defaults = new Profile[] {
                new Profile { Local = true, Name = "Codex" }, null, null, null
            };
            slots = demo ? defaults : Storage.Load("slots", defaults);
            for (int i = 0; i < 4; i++)
            {
                values[i] = slots[i] == null || demo ? new Archive() : Storage.Load(Storage.Key(slots[i]), new Archive());
                if (values[i].Updated > 0) notices[i] = "上次读数";
            }
            if (demo) slots[0] = new Profile { Name = "Demo" };
            var menu = new ContextMenu();
            for (int i = 0; i < 4; i++)
            {
                int slot = i;
                var item = new MenuItem { Header = "配置第 " + (slot + 1) + " 环…" };
                item.Click += delegate { Configure(slot); };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var pin = new MenuItem { Header = "保持置顶", IsCheckable = true };
            pin.Click += delegate { Topmost = pin.IsChecked; };
            menu.Items.Add(pin);
            var quit = new MenuItem { Header = "退出 Quota Rings" };
            quit.Click += delegate { Close(); };
            menu.Items.Add(quit);
            ContextMenu = menu;
            MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) Back(); };
            Draw();
            if (!demo)
            {
                timer.Interval = TimeSpan.FromSeconds(2);
                timer.Tick += delegate { Tick(); };
                Loaded += delegate { Tick(); timer.Start(); };
                Closed += delegate { timer.Stop(); };
            }
        }

        static TextBlock Label(string text, double size, Brush color)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = color,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        static Button ActionButton(string text, Action click)
        {
            var button = new Button {
                Content = text, Foreground = Brushes.White, Background = Track, BorderThickness = new Thickness(0),
                Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(3, 0, 0, 0), Cursor = Cursors.Hand
            };
            button.Click += delegate { click(); };
            return button;
        }

        static DockPanel Row(string left, string right, Brush color)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var value = Label(right, 13, color);
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            var name = Label(left, 13, Brushes.White);
            name.ToolTip = left;
            row.Children.Add(name);
            return row;
        }

        void Draw()
        {
            rings.Children.Clear();
            for (int n = 0; n < 4; n++)
            {
                int i = n;
                var p = slots[i];
                var a = values[i];
                var column = new StackPanel { Width = 101, Background = Brushes.Transparent,
                    Margin = new Thickness(0, 16, 0, 0), Cursor = Cursors.Hand };
                var dial = new Grid { Width = 60, Height = 60 };
                dial.Children.Add(new Ellipse { Stroke = Track, StrokeThickness = 6 });
                var color = a.Unit == "%" && a.Value < 15 ? Brushes.Orange : Green;
                if (a.Updated != 0)
                {
                    double f = a.Unit == "%" ? a.Value / 100 : a.Value > 0 ? 1 : 0;
                    if (f >= 1) dial.Children.Add(new Ellipse { Stroke = color, StrokeThickness = 6 });
                    else if (f > 0)
                    {
                        double angle = 2 * Math.PI * f;
                        var end = new Point(30 + 27 * Math.Sin(angle), 30 - 27 * Math.Cos(angle));
                        var arc = new ArcSegment(end, new Size(27, 27), 0, f > .5, SweepDirection.Clockwise, true);
                        var figure = new PathFigure { StartPoint = new Point(30, 3) };
                        figure.Segments.Add(arc);
                        var geometry = new PathGeometry();
                        geometry.Figures.Add(figure);
                        dial.Children.Add(new Shapes.Path { Data = geometry, Stroke = color, StrokeThickness = 6,
                            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    }
                }
                var mark = Label(p == null ? "+" : p.Local ? "⌘" : p.Name.Substring(0, 1).ToUpperInvariant(), 23, Brushes.White);
                mark.HorizontalAlignment = HorizontalAlignment.Center;
                dial.Children.Add(mark);
                column.Children.Add(dial);
                var number = Label(p == null ? "添加" : a.Display(), 16, i == selected ? Green : Brushes.White);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                number.FontWeight = FontWeights.SemiBold;
                number.Margin = new Thickness(0, 9, 0, 0);
                column.Children.Add(number);
                column.ToolTip = p == null ? "添加网关" : p.Name + "  " + notices[i];
                if (notices[i] != null && a.Updated != 0) column.Opacity = .66;
                column.MouseEnter += delegate { number.Foreground = Green; };
                column.MouseLeave += delegate { number.Foreground = selected == i ? Green : Brushes.White; };
                column.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                    e.Handled = true;
                    if (slots[i] == null) { Configure(i); return; }
                    SelectSlot(i == selected ? -1 : i);
                };
                rings.Children.Add(column);
            }
            DrawDetails();
        }

        void SelectSlot(int i)
        {
            selected = i;
            date = null;
            trend = false;
            Height = selected < 0 ? 128 : 403;
            if (IsVisible && Top + Height > SystemParameters.WorkArea.Bottom)
                Top = Math.Max(SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Bottom - Height);
            Draw();
        }

        void Back()
        {
            if (date != null || trend) { date = null; trend = false; DrawDetails(); }
            else SelectSlot(-1);
        }

        void DrawDetails()
        {
            content.Children.Clear();
            if (selected < 0) return;
            var a = values[selected];
            var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            actions.Children.Add(ActionButton("刷新", () => Refresh(selected)));
            actions.Children.Add(ActionButton("配置", () => Configure(selected)));
            actions.Children.Add(ActionButton(date != null || trend ? "返回" : "收起", Back));
            DockPanel.SetDock(actions, Dock.Right);
            heading.Children.Add(actions);
            var title = Label(date ?? slots[selected].Name, 16, Brushes.White);
            title.FontWeight = FontWeights.SemiBold;
            heading.Children.Add(title);
            content.Children.Add(heading);
            if (date != null)
            {
                var day = a.Days[date];
                content.Children.Add(Row("当日合计", day.Tokens.ToString("N0") + " Token  ·  " + (day.Requests.HasValue ? day.Requests.Value.ToString("N0") : "—") + " 次", Green));
                var list = new StackPanel();
                foreach (var m in day.Models())
                    list.Children.Add(Row(m.Name, m.Tokens.ToString("N0") + " Token  ·  " + m.Count.ToString("N0") + " 次", Brushes.White));
                content.Children.Add(new ScrollViewer { Content = list, Height = 143, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                content.Children.Add(Label(day.Coverage(), 12, Muted));
                return;
            }
            if (trend) { DrawTrend(a); return; }
            if (a.Updated != 0)
            {
                content.Children.Add(Row(a.Label + (a.Model == null ? "" : "  ·  " + a.Model), a.Display(), Green));
                var status = notices[selected] ?? ("更新于 " + DateTimeOffset.FromUnixTimeSeconds(a.Updated).LocalDateTime.ToString("MM-dd HH:mm:ss"));
                content.Children.Add(Row(status, a.Reset == null ? "" : a.Reset + " 重置", Muted));
                if (a.Days.Count > 0) DrawDays(a);
                else content.Children.Add(Label("已记录 " + a.History.Count + " 个本地采样", 13, Muted));
                content.Children.Add(ActionButton("查看趋势", delegate { trend = true; DrawDetails(); }));
            }
            else
            {
                content.Children.Add(Label(notices[selected] ?? "正在读取…", 14, Muted));
                content.Children.Add(ActionButton("配置数据来源", () => Configure(selected)));
            }
        }

        void DrawDays(Archive a)
        {
            var days = a.Days.OrderByDescending(p => p.Key).Take(30).Reverse().ToList();
            long high = Math.Max(1L, days.Max(p => p.Value.Tokens));
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Height = 95, Margin = new Thickness(0, 4, 0, 8) };
            var caption = Label("每日用量 · 点击柱子查看模型明细", 12, Muted);
            foreach (var item in days)
            {
                var day = item.Key;
                var shape = new Border { CornerRadius = new CornerRadius(3), Background = Green, Opacity = .68,
                    Height = Math.Max(3, 90.0 * item.Value.Tokens / high), VerticalAlignment = VerticalAlignment.Bottom };
                var hit = new Border { Background = Brushes.Transparent, Width = 384.0 / days.Count,
                    Padding = new Thickness(2, 0, 2, 0), Child = shape, Cursor = Cursors.Hand };
                hit.MouseEnter += delegate { shape.Opacity = 1; caption.Text = day + "  ·  " + item.Value.Tokens.ToString("N0") + " Token"; };
                hit.MouseLeave += delegate { shape.Opacity = .68; };
                hit.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; date = day; DrawDetails(); };
                bar.Children.Add(hit);
            }
            content.Children.Add(caption);
            content.Children.Add(bar);
        }

        void DrawTrend(Archive a)
        {
            var tabs = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (int hours in new[] { 1, 6, 24, 168, 720 })
            {
                var button = ActionButton(hours < 168 ? hours + "h" : (hours/24) + "d", delegate { range = hours; DrawDetails(); });
                if (hours == range) button.Foreground = Green;
                tabs.Children.Add(button);
            }
            content.Children.Add(tabs);
            var points = a.History.Where(p => p.Time >= Sources.Now - range * 3600).ToList();
            var caption = Label(points.Count + " 次采样", 13, Muted);
            content.Children.Add(caption);
            if (points.Count == 0) return;
            var canvas = new Canvas { Width = 380, Height = 145, Background = Brushes.Transparent };
            var span = Math.Max(1L, points.Last().Time - points.First().Time);
            var low = points.Min(p => p.Value) - 1;
            var high = points.Max(p => p.Value) + 1;
            var line = new Polyline { Stroke = Green, StrokeThickness = 2 };
            canvas.Children.Add(line);
            PointSample previous = null;
            foreach (var p in points)
            {
                double x = (p.Time - points.First().Time) * 376.0 / span;
                double y = (high - p.Value) * 130.0 / (high - low);
                if (previous != null && p.Time - previous.Time > 300)
                {
                    line = new Polyline { Stroke = Green, StrokeThickness = 2 };
                    canvas.Children.Add(line);
                }
                line.Points.Add(new Point(x, y));
                if (points.Count < 80)
                {
                    var dot = new Ellipse { Width = 4, Height = 4, Fill = Green };
                    Canvas.SetLeft(dot, x - 2); Canvas.SetTop(dot, y - 2); canvas.Children.Add(dot);
                }
                previous = p;
            }
            canvas.MouseMove += delegate(object sender, MouseEventArgs e) {
                var at = points.First().Time + span * e.GetPosition(canvas).X / 376;
                var point = points.OrderBy(p => Math.Abs(p.Time - at)).First();
                caption.Text = DateTimeOffset.FromUnixTimeSeconds(point.Time).LocalDateTime.ToString("MM-dd HH:mm:ss")
                    + "  ·  " + point.Value.ToString("0.00") + " " + a.Unit;
            };
            content.Children.Add(canvas);
        }

        void Configure(int i)
        {
            var form = new ProfileForm(slots[i]) { Owner = this };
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
                SelectSlot(updated == null ? -1 : i);
                Tick();
            }
            catch { MessageBox.Show("无法保存配置，请检查本地存储。"); }
        }

        void Tick()
        {
            for (int i = 0; i < 4; i++)
                if (slots[i] != null && Sources.Now >= next[i]) Refresh(i);
        }

        async void Refresh(int index)
        {
            if (index < 0 || updating[index] || slots[index] == null) return;
            var profile = slots[index];
            updating[index] = true;
            try
            {
                var sample = await Sources.Fetch(profile);
                if (slots[index] != profile) return;
                var history = values[index];
                if (profile.Local && history.Updated == sample.Updated && notices[index] == null)
                {
                    next[index] = Sources.Now + 8;
                    return;
                }
                history.Apply(sample);
                Storage.Save(Storage.Key(profile), history);
                notices[index] = null;
                next[index] = Sources.Now + (profile.Local ? 8 : 45);
            }
            catch (Exception e)
            {
                if (slots[index] != profile) return;
                notices[index] = e is InvalidDataException ? e.Message :
                    e is IOException || e is UnauthorizedAccessException ? "无法读写本地数据" : "连接失败，请检查配置";
                next[index] = Sources.Now + (profile.Local ? 15 : 120);
            }
            finally { updating[index] = false; Draw(); }
        }

        public void Preview(Archive sample, string day)
        {
            values[0] = sample;
            SelectSlot(0);
            date = day;
            DrawDetails();
        }
    }
}
