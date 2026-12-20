using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using static QuotaRings.Glass;

namespace QuotaRings
{
    partial class Widget
    {
        readonly RateBook prices;
        int costDays = 1;
        readonly HashSet<string> expandedCosts = new HashSet<string>();

        static TextBlock Paragraph(string text, double size, Brush ink, bool bold = false)
        {
            var element = Label(text,size,ink,bold);
            element.TextWrapping = TextWrapping.Wrap;
            element.TextTrimming = TextTrimming.None;
            return element;
        }

        FrameworkElement SpendStrip(Archive a)
        {
            var period = new SpendPeriod(a,prices,1);
            var row = new DockPanel { Margin = new Thickness(12,0,12,0), VerticalAlignment = VerticalAlignment.Center };
            var chev = GlyphIcon("chevron", 11, Muted, 1.5);
            chev.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(chev, Dock.Right);
            row.Children.Add(chev);
            var title = Label("今日花费",12,Mint,true);
            row.Children.Add(title);
            var value = Label(period.Title,12,period.HasRecords ? Brushes.White : Muted);
            value.ToolTip = period.Totals;
            value.TextAlignment = TextAlignment.Right;
            value.HorizontalAlignment = HorizontalAlignment.Right;
            row.Children.Add(value);
            var strip = Tap(row,() => { costDays = 1; expandedCosts.Clear(); Go("costs"); },false,true);
            strip.Height = 34; strip.CornerRadius = new CornerRadius(11);
            strip.BorderBrush = White(24);
            strip.BorderThickness = new Thickness(0.75);
            strip.VerticalAlignment = VerticalAlignment.Bottom;
            return strip;
        }

        FrameworkElement CostsPage(Archive a)
        {
            var period = new SpendPeriod(a,prices,costDays);
            var stack = new DockPanel();
            var tabs = new UniformGrid { Rows = 1 };
            foreach (int days in new[] { 1,7,30 })
                tabs.Children.Add(Control(days == 1 ? "今天" : "近 " + days + " 天",
                    () => { costDays = days; detailList = null; DrawDetails(); },false,days == costDays));
            var tabsHost = new Border
            {
                Margin = new Thickness(0, 0, 0, 7),
                CornerRadius = new CornerRadius(14),
                Background = White(20),
                BorderBrush = White(36),
                BorderThickness = new Thickness(0.75),
                Padding = new Thickness(2),
                Child = tabs
            };
            DockPanel.SetDock(tabsHost, Dock.Top);
            stack.Children.Add(tabsHost);
            var note = Label("估算仅作参考 · 同一调用在不同圆环可能重复出现",10.5,Muted);
            note.Margin = new Thickness(0,6,0,0);
            DockPanel.SetDock(note,Dock.Bottom);
            stack.Children.Add(note);
            var list = new StackPanel();
            list.Children.Add(Paragraph(period.Totals,16,Mint,true));
            if (period.Models.Count == 0)
            {
                var prompt = Paragraph(slots[selected].Local ?
                    "有本机 Token 记录后显示花费。订阅额度百分比无法换算金额。" :
                    "只有余额或汇总时无法按模型分摊。请使用带调用明细的网关。",12,Muted);
                prompt.Margin = new Thickness(0,12,0,8);
                list.Children.Add(prompt);
                if (Sources.ValidModel(a.Model)) list.Children.Add(Control("设置 " + a.Model + " 单价", () => EditRate(a.Model)));
            }
            else if (period.Partial)
                list.Children.Add(Paragraph("明细不全或有模型待计价，金额可能与汇总不同。",11,Brushes.Orange));
            foreach (var m in period.Models)
            {
                bool open = expandedCosts.Contains(m.Name);
                list.Children.Add(new Border { Height=1, Background=White(36), Margin=new Thickness(0,7,0,3) });
                var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
                Right(row,Control(prices.Override(m.Name) == null ? "设单价" : "编辑单价",() => EditRate(m.Name),false,true));
                var head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var arrow = GlyphIcon(open ? "chevron-down" : "chevron", 10, Muted, 1.5);
                arrow.Margin = new Thickness(0, 0, 6, 0);
                head.Children.Add(arrow);
                var text = Label(m.Name,12,Brushes.White,true);
                text.ToolTip = m.Name + " · 查看 Token 明细";
                head.Children.Add(text);
                var toggle = Tap(head,() => {
                    if (!expandedCosts.Add(m.Name)) expandedCosts.Remove(m.Name);
                    DrawDetails();
                });
                toggle.HorizontalAlignment = HorizontalAlignment.Left;
                row.Children.Add(toggle);
                list.Children.Add(row);
                var amount = Paragraph(m.Spend.Label(m.Count),12,m.Spend.Priced > 0 ? Brushes.White : Brushes.Orange);
                var usage = Paragraph($"{m.Tokens:N0} Token · {m.Count:N0} 次调用",11,Muted);
                amount.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                usage.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                if (amount.DesiredSize.Width + usage.DesiredSize.Width < 294)
                {
                    var stats = new DockPanel();
                    Right(stats,usage);
                    stats.Children.Add(amount);
                    list.Children.Add(stats);
                }
                else { list.Children.Add(amount); list.Children.Add(usage); }
                if (!open) continue;
                var p = m.Spend.Parts;
                if (m.Spend.SplitCount > 0)
                    list.Children.Add(Paragraph($"普通输入 {p.Input:N0} · 输出 {p.Output:N0}\n缓存读取 {p.Cached:N0} · 写入 {p.Written:N0}",11,Brushes.White));
                if (m.Spend.SplitCount != m.Count) list.Children.Add(Paragraph("部分记录仅有总量。四项单价填成相同值可按总量估算。",11,Muted));
            }
            stack.Children.Add(Scrollable(list));
            return stack;
        }

        void EditRate(string model)
        {
            var initial = prices.Lookup(model);
            var panel = new StackPanel { Margin = new Thickness(22, 16, 22, 20) };
            var ownerWin = inspector.IsVisible ? inspector : (studioWindow != null && studioWindow.IsVisible ? (Window)studioWindow : this);
            var dialog = new Window { Owner=ownerWin, WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=392, SizeToContent=SizeToContent.Height, ResizeMode=ResizeMode.NoResize, ShowInTaskbar=false,
                Title="Quota Rings · 自定义单价", Content=panel };
            FluentTheme.ApplyChrome(dialog);
            panel.Children.Add(Paragraph(model, 14, Brushes.White, true));
            var row = new DockPanel { Margin=new Thickness(0, 12, 0, 10) };
            var units = new ComboBox { ItemsSource=new[] { "USD","CNY" }, Width=92,
                SelectedValue=initial?.Currency ?? "USD", VerticalAlignment=VerticalAlignment.Center };
            Right(row, units);
            row.Children.Add(Label("每 100 万 Token", 12, Muted));
            panel.Children.Add(row);
            var inputs = new TextBox[4];
            double?[] existing = { initial?.Input,initial?.Output,initial?.Cached,initial?.Written };
            var fields = new UniformGrid { Columns=2, Rows=2 };
            for (int i = 0; i < 4; i++)
            {
                var cell = new DockPanel { Margin=new Thickness(0, 5, 8, 5) };
                var title = Label(new[] {"输入","输出","缓存读","缓存写"}[i], 12, Muted);
                title.Width = 46;
                cell.Children.Add(title);
                var input = new TextBox { Text=existing[i]?.ToString("G10",CultureInfo.InvariantCulture) ?? "",
                    VerticalContentAlignment=VerticalAlignment.Center, MaxLength=24 };
                System.Windows.Automation.AutomationProperties.SetName(input, title.Text + "单价");
                cell.Children.Add(inputs[i] = input);
                fields.Children.Add(cell);
            }
            panel.Children.Add(fields);
            var tip = Paragraph("缓存留空按输入价。按固定单价重算同名模型，实扣和网关金额保留。", 11.5, Muted);
            tip.Margin = new Thickness(0, 10, 0, 14);
            panel.Children.Add(tip);
            var buttons = new UniformGrid { Rows=1, Height=36 };
            var reset = new Button { Content="恢复默认", IsEnabled=prices.Override(model) != null, Padding=new Thickness(8, 0, 8, 0) };
            var cancel = new Button { Content="取消", IsCancel=true, Margin=new Thickness(8, 0, 8, 0), Padding=new Thickness(8, 0, 8, 0) };
            var save = new Button { Content="保存单价", IsDefault=true, Padding=new Thickness(8, 0, 8, 0) };
            FluentTheme.MakePrimary(save);
            buttons.Children.Add(reset); buttons.Children.Add(cancel); buttons.Children.Add(save);
            panel.Children.Add(buttons);
            Action<ModelRate> apply = rate => {
                try { prices.Set(model,rate,!demo); dialog.DialogResult=true; }
                catch { tip.Text="无法保存单价，请检查本地文件权限。"; tip.Foreground=Brushes.Orange; }
            };
            reset.Click += delegate { apply(null); };
            save.Click += delegate {
                var nums = inputs.Select(f => Sources.Number(f.Text.Trim().Replace('，','.'))).ToArray();
                if (String.IsNullOrWhiteSpace(inputs[2].Text)) nums[2] = nums[0];
                if (String.IsNullOrWhiteSpace(inputs[3].Text)) nums[3] = nums[0];
                if (nums.Any(n => !n.HasValue || n < 0 || n > 1e7))
                {
                    tip.Text="请输入 0 到 1000 万之间的单价。缓存项可留空。"; tip.Foreground=Brushes.Orange; return;
                }
                apply(new ModelRate { Currency=(string)units.SelectedItem, Input=nums[0].Value, Output=nums[1].Value,
                    Cached=nums[2].Value, Written=nums[3].Value });
            };
            popup=true;
            try { if (dialog.ShowDialog() == true) DrawDetails(); }
            finally { popup=false; }
        }
    }
}
