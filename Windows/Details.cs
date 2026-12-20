using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using static QuotaRings.Glass;

namespace QuotaRings
{
    partial class Widget
    {
        string page = "summary", date;
        bool used, absolute;
        int range = 24;
        TextBlock countdown;
        TextBlock countdown5h;
        TextBlock countdownWeek;
        ScrollViewer detailList;

        void UpdateSummaryCountdowns()
        {
            if (selected < 0 || page != "summary" || absolute) return;
            var a = values[selected];
            if (countdown != null)
                countdown.Text = Clock(a, false) + " 后重置";
            Meter m5, mW;
            if (a.GetDualMeters(out m5, out mW))
            {
                if (countdown5h != null && m5.ResetAt.HasValue)
                    countdown5h.Text = ClockFor(m5.ResetAt, m5.Value, false) + " 后重置";
                if (countdownWeek != null && mW.ResetAt.HasValue)
                    countdownWeek.Text = ClockFor(mW.ResetAt, mW.Value, false) + " 后重置";
            }
        }

        static Border Tap(UIElement child, Action action, bool active = false, bool round = false)
        {
            var normal = White(active ? (byte)44 : round ? (byte)19 : (byte)0);
            var button = new Border
            {
                Child = child,
                Cursor = Cursors.Hand,
                CornerRadius = new CornerRadius(14),
                Background = normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            button.MouseEnter += delegate { button.Background = White(58); };
            button.MouseLeave += delegate { button.Background = normal; };
            button.MouseLeftButtonDown += (s, e) => { e.Handled = true; action(); };
            return button;
        }

        static Border Control(string text, Action action, bool round = false, bool active = false)
        {
            var label = Label(text, round ? 16 : 12, active && round ? Mint : Brushes.White, !round);
            label.TextAlignment = TextAlignment.Center;
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            var b = Tap(label, action, active, round);
            if (round) b.Width = 26;
            else b.Padding = new Thickness(8, 0, 8, 0);
            b.Height = 26;
            return b;
        }

        static Border IconControl(string iconKind, Action action, bool active = false, string toolTip = null, double iconSize = 12)
        {
            Brush ink = active ? Mint : Brushes.White;
            var b = Tap(GlyphIcon(iconKind, iconSize, ink), action, active, true);
            b.Width = 26;
            b.Height = 26;
            if (!string.IsNullOrEmpty(toolTip)) b.ToolTip = toolTip;
            return b;
        }

        static void Right(DockPanel parent, FrameworkElement child, double gap = 6)
        {
            child.Margin = new Thickness(gap, 0, 0, 0);
            DockPanel.SetDock(child, Dock.Right);
            parent.Children.Add(child);
        }

        void Go(string destination)
        {
            detailList = null;
            page = destination;
            DrawDetails();
        }

        void DrawDetails()
        {
            double offset = detailList?.VerticalOffset ?? 0;
            detailList = null;
            sheet.Children.Clear();
            countdown = null;
            countdown5h = null;
            countdownWeek = null;
            if (selected < 0) return;
            int i = selected;
            var source = slots[i];
            var a = values[i];
            var header = new DockPanel { VerticalAlignment = VerticalAlignment.Top, Height = 28 };
            Right(header, IconControl("close", () => SelectSlot(-1), false, "关闭", 11));
            Right(header, IconControl("pin", () => { pinned = !pinned; inspector.Topmost = pinned || Topmost; DrawDetails(); }, pinned, "固定详情卡", 13));
            if (page != "summary")
            {
                var back = IconControl("back", () => Go(page == "day" ? "daily" : "summary"), false, "返回", 12);
                back.Margin = new Thickness(0, 0, 8, 0);
                DockPanel.SetDock(back, Dock.Left);
                header.Children.Add(back);
            }
            var title = page == "day" ? date + " · 模型明细" : page == "daily" ? "每日用量" :
                page == "costs" ? "模型花费 · " + source.Name :
                page == "trend" ? (a.Unit == "%" ? "剩余额度趋势" : "余额趋势") :
                page == "models" ? "共用额度的模型" : source.Name;
            header.Children.Add(Label(title, 15, Brushes.White, true));
            sheet.Children.Add(header);
            var footer = new DockPanel { Height = 28, VerticalAlignment = VerticalAlignment.Bottom };
            var refreshBtn = IconControl("refresh", () => Refresh(i), false, "立即刷新", 13);
            DockPanel.SetDock(refreshBtn, Dock.Left);
            footer.Children.Add(refreshBtn);
            Right(footer, IconControl("more", () => MenuFor(inspector, i), false, "更多操作", 13));
            Right(footer, IconControl("settings", () => OpenStudio(0), false, "打开 Studio 控制台", 12.5), 4);
            if (a.Updated != 0)
            {
                if (page == "trend")
                {
                    Right(footer, Control("额度", () => Go("summary")));
                }
                else
                {
                    var trendBody = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var trendIcon = GlyphIcon("trend", 12, Brushes.White, 1.55);
                    trendIcon.Margin = new Thickness(0, 0, 4, 0);
                    trendBody.Children.Add(trendIcon);
                    trendBody.Children.Add(Label("趋势", 12, Brushes.White, true));
                    var trendBtn = Tap(trendBody, () => Go("trend"));
                    trendBtn.Padding = new Thickness(8, 0, 8, 0);
                    trendBtn.Height = 26;
                    Right(footer, trendBtn);
                }
            }
            if (a.Days.Count > 0) Right(footer, Control(page == "daily" ? "额度" : "每日用量",
                () => Go(page == "daily" ? "summary" : "daily")), a.Updated != 0 ? 2 : 6);
            var stamp = a.Updated > 0 ? "更新于 " + DateTimeOffset.FromUnixTimeSeconds(a.Updated).LocalDateTime.ToString("HH:mm:ss") : "";
            var warning = notices[i] ?? (a.ResetAt <= Sources.Now ? "等待重置确认" : null);
            var info = Label(warning ?? stamp, 11.5, warning == null ? Muted : Brushes.Orange);
            info.Margin = new Thickness(8, 0, 8, 0);
            info.ToolTip = info.Text;
            footer.Children.Add(info);
            sheet.Children.Add(footer);
            sheet.Children.Add(new Border { Height = 1, Background = White(36), VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 37) });
            var main = new Grid { Margin = new Thickness(0, 38, 0, 47), ClipToBounds = true };
            sheet.Children.Add(main);
            if (page == "day" && a.Days.ContainsKey(date)) main.Children.Add(DayPage(a.Days[date]));
            else if (page == "daily") main.Children.Add(DaysPage(a));
            else if (page == "trend") main.Children.Add(TrendPage(a));
            else if (page == "models") main.Children.Add(ModelsPage(a));
            else if (page == "costs") main.Children.Add(CostsPage(a));
            else
            {
                var summary = Summary(a,source,i);
                summary.Margin = new Thickness(0,0,0,43);
                main.Children.Add(summary);
                main.Children.Add(SpendStrip(a));
            }
            if (offset > 0) detailList?.ScrollToVerticalOffset(offset);
        }

        FrameworkElement Summary(Archive a, Profile profile, int i)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (a.Updated == 0 || a.Unit != "%")
            {
                var top = Label(a.Updated == 0 ? notices[i] ?? "正在读取…" : a.Display(), a.Updated == 0 ? 14 : 32, Brushes.White, true);
                top.TextAlignment = TextAlignment.Center;
                top.Margin = new Thickness(0, 0, 0, 12);
                stack.Children.Add(top);
                bool connect = profile.Icon() == "claude" && !ClaudeStatus.Connected();
                stack.Children.Add(Control(connect ? "连接 Claude Code 状态栏" : "配置数据来源", () => {
                    if (connect) ConnectClaude(); else Configure(i);
                }));
                return stack;
            }
            Meter m5, mW;
            if (a.GetDualMeters(out m5, out mW))
            {
                return DualSummary(a, profile, i, m5, mW);
            }
            var row = new DockPanel { Height = 98 };
            var ring = Dial(97, 7, used ? 1 - Level(a) : Level(a), true);
            var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var number = Label(used ? (100 - a.Value).ToString("0") + "%" : a.Display(), 24, Brushes.White, true);
            number.TextAlignment = TextAlignment.Center;
            var sub = Label(used ? "已用" : "剩余", 11, Muted);
            sub.TextAlignment = TextAlignment.Center;
            center.Children.Add(number); center.Children.Add(sub); ring.Children.Add(center);
            row.Children.Add(Tap(ring, () => { used = !used; DrawDetails(); }));
            var fields = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(19, 0, 0, 0) };
            fields.Children.Add(Label(a.Label + (a.Label == "每日 Token" && a.Usage != null ? " · " + a.Usage : "额度"), 11.5, Muted, true));
            if (a.ResetAt.HasValue)
            {
                countdown = Label(absolute ? a.Reset + " 重置" : Clock(a, false) + " 后重置", 16, Brushes.White, true);
                var clock = Tap(countdown, () => { absolute = !absolute; DrawDetails(); });
                clock.HorizontalAlignment = HorizontalAlignment.Left;
                clock.Margin = new Thickness(0, 5, 0, 5);
                fields.Children.Add(clock);
            }
            else fields.Children.Add(Label(a.Value >= 100 ? "已满" : "剩余 " + a.Display(), 16, Brushes.White, true));
            string modelText = a.Model ?? (a.Models.Count > 0 ? "共用额度的模型" : profile.Name);
            if (a.Models.Count > 0)
            {
                var modelRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                modelRow.Children.Add(Label(modelText, 12, Muted));
                var chev = GlyphIcon("chevron", 10, Muted, 1.5);
                chev.Margin = new Thickness(4, 0, 0, 0);
                modelRow.Children.Add(chev);
                var modelBtn = Tap(modelRow, () => Go("models"));
                modelBtn.HorizontalAlignment = HorizontalAlignment.Left;
                fields.Children.Add(modelBtn);
            }
            else
            {
                fields.Children.Add(Label(modelText, 12, Muted));
            }
            row.Children.Add(fields);
            stack.Children.Add(row);
            if (a.Meters.Count > 1)
            {
                var choices = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
                foreach (var m in a.Meters)
                    choices.Children.Add(Control($"{m.Name}   {m.Value:0}%", () => SetPeriod(i, m.Name), false, a.Label == m.Name));
                stack.Children.Add(new Border
                {
                    Margin = new Thickness(0, 10, 0, 0),
                    CornerRadius = new CornerRadius(14),
                    Background = White(20),
                    BorderBrush = White(36),
                    BorderThickness = new Thickness(0.75),
                    Padding = new Thickness(2),
                    Child = choices
                });
            }
            return stack;
        }

        static string FormatResetText(Meter m, bool showAbsolute)
        {
            if (!m.ResetAt.HasValue) return m.Value >= 100 ? "额度已满" : "—";
            if (showAbsolute)
                return DateTimeOffset.FromUnixTimeSeconds(m.ResetAt.Value).LocalDateTime.ToString("MM-dd HH:mm") + " 重置";
            return ClockFor(m.ResetAt, m.Value, false) + " 后重置";
        }

        FrameworkElement DualSummary(Archive a, Profile profile, int i, Meter m5, Meter mW)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            double r5 = used ? 1.0 - m5.Value / 100.0 : m5.Value / 100.0;
            double rW = used ? 1.0 - mW.Value / 100.0 : mW.Value / 100.0;
            double v5 = used ? Math.Max(0, 100.0 - m5.Value) : m5.Value;
            double vW = used ? Math.Max(0, 100.0 - mW.Value) : mW.Value;
            string style = RingStyleCode;
            bool unified = style == "B";
            Brush c5 = HealthBrush(m5.Value / 100.0, true);
            Brush cW = WeekBrush(mW.Value / 100.0, unified, true);

            var row = new DockPanel { Height = 122 };
            var ring = DualDial(96, 6.8, 5.2, 3.6, r5, rW, style, false, true);
            var centerBox = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var brand = Mark(profile.Icon());
            brand.Width = brand.Height = 28;
            if (style == "C") brand.Margin = new Thickness(0, 0, 0, 5);
            centerBox.Children.Add(brand);
            var modeHint = Label(used ? "已用" : "剩余", 10, Muted);
            modeHint.TextAlignment = TextAlignment.Center;
            modeHint.Margin = new Thickness(0, 1, 0, 0);
            if (style != "C") centerBox.Children.Add(modeHint);
            ring.Children.Add(centerBox);
            var ringTap = Tap(ring, () => { used = !used; DrawDetails(); });
            ringTap.CornerRadius = new CornerRadius(48);
            ringTap.VerticalAlignment = VerticalAlignment.Center;
            ringTap.ToolTip = "点击切换剩余 / 已用视角";
            row.Children.Add(ringTap);

            var fields = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            fields.Children.Add(DualMeterBlock("5 小时", v5, c5, m5, ref countdown5h));
            var weekBlock = DualMeterBlock("每周", vW, cW, mW, ref countdownWeek);
            weekBlock.Margin = new Thickness(0, 9, 0, 0);
            fields.Children.Add(weekBlock);

            string modelText = a.Model ?? (a.Models.Count > 0 ? "共用额度的模型" : profile.Name);
            if (a.Models.Count > 0)
            {
                var modelRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                modelRow.Children.Add(Label(modelText, 11.5, Muted));
                var chev = GlyphIcon("chevron", 9.5, Muted, 1.5);
                chev.Margin = new Thickness(4, 0, 0, 0);
                modelRow.Children.Add(chev);
                var modelBtn = Tap(modelRow, () => Go("models"));
                modelBtn.HorizontalAlignment = HorizontalAlignment.Left;
                modelBtn.Margin = new Thickness(0, 6, 0, 0);
                modelBtn.Padding = new Thickness(4, 1, 4, 1);
                fields.Children.Add(modelBtn);
            }
            else
            {
                var ml = Label(modelText, 11.5, Muted);
                ml.Margin = new Thickness(0, 6, 0, 0);
                fields.Children.Add(ml);
            }

            row.Children.Add(fields);
            stack.Children.Add(row);
            return stack;
        }

        StackPanel DualMeterBlock(string title, double pct, Brush accent, Meter meter, ref TextBlock clockLabel)
        {
            var block = new StackPanel();
            var head = new DockPanel();
            var valText = Label(pct.ToString("0") + "%", 14.5, Brushes.White, true);
            DockPanel.SetDock(valText, Dock.Right);
            head.Children.Add(valText);

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = accent, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            left.Children.Add(Label(title, 12, White(235), true));
            head.Children.Add(left);
            block.Children.Add(head);

            var barHost = new Grid { Height = 5, Margin = new Thickness(0, 4, 0, 3) };
            barHost.Children.Add(new Border { Background = White(28), CornerRadius = new CornerRadius(2.5) });
            double fillWidth = Math.Max(0, Math.Min(1.0, pct / 100.0)) * 212.0;
            if (fillWidth > 0.5)
                barHost.Children.Add(new Border { Background = accent, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(5, fillWidth) });
            block.Children.Add(barHost);

            var sub = Label(FormatResetText(meter, absolute), 11, Muted);
            clockLabel = sub;
            var clockTap = Tap(sub, () => { absolute = !absolute; DrawDetails(); });
            clockTap.HorizontalAlignment = HorizontalAlignment.Left;
            clockTap.Padding = new Thickness(2, 0, 4, 0);
            clockTap.CornerRadius = new CornerRadius(5);
            block.Children.Add(clockTap);
            return block;
        }

        ScrollViewer Scrollable(StackPanel list)
        {
            detailList = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            return detailList;
        }

        FrameworkElement ModelsPage(Archive a)
        {
            var list = new StackPanel();
            foreach (var name in a.Models.Distinct())
            {
                var line = Label(name, 13, name == a.Model ? Mint : Brushes.White);
                line.Margin = new Thickness(0, 5, 0, 5); line.ToolTip = name;
                list.Children.Add(line);
            }
            return Scrollable(list);
        }

        static DockPanel Totals(string label, DailyUsage day)
        {
            var line = new DockPanel { Height = 21 };
            if (day.Requests.HasValue) Right(line, Label($"· {day.Requests:N0} 次", 12, Muted));
            Right(line, Label($"{day.Tokens:N0} Token", 12, Mint, true));
            line.Children.Add(Label(label, 12, Muted));
            return line;
        }

        FrameworkElement DaysPage(Archive a)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var days = a.Days.OrderByDescending(d => d.Key).Take(30).Reverse().ToList();
            if (days.Count == 0) return stack;
            var latest = days.Last();
            stack.Children.Add(Totals(latest.Key, latest.Value));
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Height = 90, Margin = new Thickness(0, 8, 0, 7) };
            var high = Math.Max(1, days.Max(d => d.Value.Tokens));
            Border highlight = null;
            foreach (var item in days)
            {
                var shape = new Border { CornerRadius = new CornerRadius(3), Background = Mint,
                    Height = Math.Max(2, 87.0 * item.Value.Tokens / high), VerticalAlignment = VerticalAlignment.Bottom,
                    Opacity = item.Key == latest.Key ? 1 : .44 };
                var hit = Tap(shape, () => { date = item.Key; Go("day"); });
                hit.Width = 328.0 / days.Count;
                hit.Padding = new Thickness(days.Count > 20 ? 1 : 2, 0, days.Count > 20 ? 1 : 2, 0);
                if (item.Key == latest.Key) highlight = shape;
                hit.MouseEnter += delegate {
                    if (highlight != null) highlight.Opacity = .44;
                    shape.Opacity = 1; highlight = shape;
                    stack.Children.RemoveAt(0); stack.Children.Insert(0, Totals(item.Key, item.Value));
                };
                bar.Children.Add(hit);
            }
            stack.Children.Add(bar);
            var axis = new DockPanel();
            Right(axis, Label(latest.Key.Substring(5), 11, Muted));
            axis.Children.Add(Label(days.First().Key.Substring(5), 11, Muted));
            var hint = Label(days.Count + " 天有记录 · 点柱子查看模型", 11, Muted);
            hint.TextAlignment = TextAlignment.Center;
            axis.Children.Add(hint);
            stack.Children.Add(axis);
            return stack;
        }

        FrameworkElement DayPage(DailyUsage day)
        {
            var stack = new DockPanel();
            var total = Totals(day.LoggedOnly ? "已记录" : "当日合计", day);
            DockPanel.SetDock(total, Dock.Top);
            stack.Children.Add(total);
            var billing = new DailySpend(day, prices);
            var cost = Label(billing.Label(),12,Brushes.White,true);
            DockPanel.SetDock(cost,Dock.Top);
            stack.Children.Add(cost);
            var coverage = Label(day.Coverage(), 11.5, day.LoggedOnly || day.Local || day.Calls.Count != day.Requests ||
                day.Calls.Values.Sum(c => c.Tokens) != day.Tokens ? Brushes.Orange : Mint);
            DockPanel.SetDock(coverage, Dock.Bottom);
            stack.Children.Add(coverage);
            var list = new StackPanel();
            long sum = Math.Max(1, day.Calls.Values.Sum(c => c.Tokens));
            foreach (var m in billing.Models)
            {
                var row = new DockPanel { Margin = new Thickness(0, 6, 0, 4) };
                var count = Label($"{m.Count:N0} 次", 12, Brushes.White);
                count.Width = 48; count.TextAlignment = TextAlignment.Right;
                Right(row, count); Right(row, Label($"{m.Tokens:N0} Token", 12, Brushes.White));
                var name = Label(m.Name, 12, Brushes.White, true);
                name.ToolTip = m.Name;
                row.Children.Add(name); list.Children.Add(row);
                list.Children.Add(Paragraph(m.Spend.Label(m.Count),11,Muted));
                var meter = new Grid { Height = 3, Background = White(22) };
                meter.Children.Add(new Border { Background = Mint, HorizontalAlignment = HorizontalAlignment.Left,
                    Width = 307.0 * m.Tokens / sum, CornerRadius = new CornerRadius(2) });
                list.Children.Add(meter);
            }
            stack.Children.Add(Scrollable(list));
            return stack;
        }

        FrameworkElement TrendPage(Archive a)
        {
            var stack = new StackPanel();
            var tabs = new DockPanel();
            foreach (int h in new[] { 720, 168, 24, 6, 1 })
                Right(tabs, Control(h < 168 ? h + "h" : h / 24 + "d", () => { range = h; DrawDetails(); }, false, h == range), 2);
            tabs.Children.Add(Label(a.Label, 12, Muted));
            stack.Children.Add(tabs);
            var points = a.History.Where(p => p.Time >= Sources.Now - range * 3600 && (p.Period == null || p.Period == a.Label)).ToList();
            var caption = Label(points.Count + " 次采样", 12, Muted);
            caption.Margin = new Thickness(0, 6, 0, 6);
            stack.Children.Add(caption);
            if (points.Count == 0) return stack;
            var canvas = new Canvas { Width = 320, Height = 90, Background = Brushes.Transparent };
            var span = Math.Max(1L, points.Last().Time - points.First().Time);
            var low = points.Min(p => p.Value) - 1;
            var high = points.Max(p => p.Value) + 1;
            var line = new Polyline { Stroke = Mint, StrokeThickness = 2 };
            canvas.Children.Add(line);
            PointSample previous = null;
            foreach (var p in points)
            {
                double x = (p.Time - points.First().Time) * 316.0 / span;
                double y = (high - p.Value) * 80.0 / (high - low);
                if (previous != null && p.Time - previous.Time > 300)
                {
                    line = new Polyline { Stroke = Mint, StrokeThickness = 2 };
                    canvas.Children.Add(line);
                }
                else if (previous != null) line.Points.Add(new Point(x, line.Points.Last().Y));
                line.Points.Add(new Point(x, y));
                if (points.Count < 80) Place(canvas, new Ellipse { Width = 4, Height = 4, Fill = Mint }, x - 2, y - 2);
                previous = p;
            }
            canvas.MouseMove += (sender, e) => {
                var at = points.First().Time + span * e.GetPosition(canvas).X / 316;
                var point = points.OrderBy(p => Math.Abs(p.Time - at)).First();
                caption.Text = DateTimeOffset.FromUnixTimeSeconds(point.Time).LocalDateTime.ToString("MM-dd HH:mm:ss")
                    + "  ·  " + point.Value.ToString("0.00") + " " + a.Unit;
            };
            stack.Children.Add(canvas);
            return stack;
        }

        internal Window Preview(Archive sample, string destination)
        {
            slots[3] = new Profile { Name = "Demo", Server = "https://example.invalid" };
            for (int i = 0; i < 3; i++) values[i] = new Archive { Updated = Sources.Now, Value = new[] { 84, 96, 65 }[i] };
            values[3] = sample;
            hovering = -1;
            if (destination == "widget") { Draw(); cardGlass?.UpdateBackdrop(true); return this; }
            if (destination == "column" || destination == "column-bubble")
            {
                SelectSlot(-1);
                MoveTo(destination == "column" ? SnapEdge.Left : SnapEdge.Right,false);
                if (!Vertical || Width != 110 || Height != 428) throw new Exception("Column dimensions");
                for (int n=0;n<4;n++)
                    if (SlotAt(new Point(Width/2,RowCenter(n))) != order[n]) throw new Exception("Vertical hit region");
                if (!bubble.IsVisible || bubble.Height != 64 || bubble.Left < WorkArea().Left ||
                    (docked == SnapEdge.Left ? bubble.Left < Left+Width : bubble.Left+bubble.Width > Left))
                    throw new Exception("Side bubble location");
                cardGlass?.UpdateBackdrop(true);
                return destination == "column" ? this : bubble;
            }
            if (destination == "bubble")
            {
                Enqueue(new TurnDone("codex","gpt-5.4","整理本周各平台全部额度和费用并生成报告",DateTimeOffset.Now,"demo"));
                if (!bubble.IsVisible || bubble.IsActive || bubble.IsHitTestVisible) throw new Exception("Bubble stole focus");
                return bubble;
            }
            selected = 3; date = "2026-04-14"; page = destination;
            string today = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            bool tempDay = !sample.Days.ContainsKey(today) && (page == "summary" || page == "costs");
            if (tempDay) sample.Days[today] = sample.Days[date];
            DrawDetails();
            if (tempDay) sample.Days.Remove(today);
            inspector.Show(); inspector.UpdateLayout();
            inspectorGlass?.UpdateBackdrop(true);
            return inspector;
        }
    }
}
