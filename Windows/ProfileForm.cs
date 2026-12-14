using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QuotaRings
{
    class ProfileForm : Window
    {
        readonly ComboBox kind = new ComboBox();
        readonly ComboBox mode = new ComboBox();
        readonly TextBox name = new TextBox(), address = new TextBox(), route = new TextBox();
        readonly TextBox field = new TextBox(), limit = new TextBox();
        readonly PasswordBox secret = new PasswordBox();
        readonly CheckBox apiHeader = new CheckBox { Content = "使用 x-api-key 请求头认证", Margin = new Thickness(0, 10, 0, 2) };
        readonly TextBlock message = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = FluentTheme.SubtleTextBrush, Margin = new Thickness(0, 8, 0, 4) };
        readonly StackPanel form = new StackPanel { Margin = new Thickness(20, 14, 20, 20) };
        readonly StackPanel network = new StackPanel();
        readonly Profile previous;
        public Profile Result;

        public ProfileForm(Profile profile)
        {
            previous = profile;
            Title = "Quota Rings · 配置数据来源";
            Width = 446;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height - 24;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            FluentTheme.ApplyChrome(this);

            Content = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            // 顶部来源选择卡片
            var sourceSection = Card();
            sourceSection.Children.Add(SectionLabel("来源类型"));
            var builtin = new[] { "codex", "gemini", "partner", "claude" };
            foreach (var label in new[] { "自定义网关", "DeepSeek", "OpenRouter" }) kind.Items.Add(label);
            foreach (var id in builtin) kind.Items.Add(Profile.Builtin(id).Name);
            foreach (var choice in SwitchDb.Choices()) kind.Items.Add(choice);
            kind.SelectedIndex = profile != null && profile.Local ? 3 + Array.IndexOf(builtin, profile.Icon()) : 0;
            if (profile?.SwitchId != null)
            {
                foreach (var item in kind.Items)
                    if (item is SwitchDb.Choice option && option.Id == profile.SwitchId) kind.SelectedItem = option;
            }
            sourceSection.Children.Add(kind);
            form.Children.Add(WrapCard(sourceSection));

            // 网关与认证分组卡片
            var networkHost = WrapCard(network);
            networkHost.Margin = new Thickness(0, 12, 0, 0);
            form.Children.Add(networkHost);

            mode.ItemsSource = new[] { "自动识别", "剩余百分比（0–100）", "已用 / 总额", "剩余 / 总额", "余额 · 人民币", "余额 · 美元" };
            mode.SelectedIndex = 0;
            Add("名称", name, topMargin: 0);
            Add("HTTPS 地址", address);
            Add("API 密钥（同地址留空可沿用已保存密钥）", secret);
            network.Children.Add(apiHeader);
            Add("读取方式", mode);
            Add("查询路径（自动识别时可留空）", route);
            Add("数值字段（例如 data.spent）", field);
            Add("总额字段或固定数字（例如 data.limit）", limit);

            if (profile != null && !profile.Local)
            {
                name.Text = profile.Name;
                address.Text = profile.Server;
                route.Text = profile.Route;
                field.Text = profile.Field;
                limit.Text = profile.Limit;
                mode.SelectedIndex = profile.Mode;
                apiHeader.IsChecked = profile.ApiHeader;
            }

            Action update = () => {
                int i = kind.SelectedIndex;
                var chosen = kind.SelectedItem as SwitchDb.Choice;
                bool showNetwork = !(i >= 3 && chosen == null);
                networkHost.Visibility = showNetwork ? Visibility.Visible : Visibility.Collapsed;
                address.IsEnabled = chosen == null;
                secret.IsEnabled = chosen == null;
                message.Foreground = FluentTheme.SubtleTextBrush;
                message.Text = chosen != null ? "从对应 CC Switch 配置只读获取密钥，地址和配置需保持一致。" :
                    i == 6 ? "首次使用请先连接 Claude Code 状态栏，随后会自动上报额度。" :
                    i == 4 || i == 5 ? "读取正在运行的 Antigravity 本机 Hub 额度。" :
                    i == 3 ? "自动读取本机 ~/.codex/sessions 近期对话中的额度事件。" : "";
            };
            update();

            kind.SelectionChanged += delegate {
                int i = kind.SelectedIndex;
                update();
                name.Text = i == 1 ? "DeepSeek" : i == 2 ? "OpenRouter" : "";
                address.Text = i == 1 ? "https://api.deepseek.com" : i == 2 ? "https://openrouter.ai" : "";
                route.Text = i == 1 ? "/user/balance" : i == 2 ? "/api/v1/credits" : "";
                if (kind.SelectedItem is SwitchDb.Choice choice)
                {
                    address.Text = choice.Server;
                    name.Text = new Uri(choice.Server).Host;
                }
                secret.Clear();
                mode.SelectedIndex = 0;
                apiHeader.IsChecked = false;
            };

            form.Children.Add(message);

            var save = new Button { Content = "测试并保存", IsDefault = true, Margin = new Thickness(0, 6, 0, 0) };
            FluentTheme.MakePrimary(save);
            save.Click += async delegate {
                if (kind.SelectedIndex >= 3 && kind.SelectedIndex < 7)
                {
                    Result = Profile.Builtin(builtin[kind.SelectedIndex - 3]);
                    DialogResult = true;
                    return;
                }
                form.IsEnabled = false;
                message.Foreground = Glass.Mint;
                message.Text = "正在查询额度…";
                try
                {
                    var p = new Profile {
                        Name = name.Text.Trim(),
                        Route = route.Text.Trim(),
                        Server = Sources.Normalize(address.Text),
                        Mode = mode.SelectedIndex,
                        Field = field.Text.Trim(),
                        Limit = limit.Text.Trim(),
                        ApiHeader = apiHeader.IsChecked == true
                    };
                    if (p.Name == "") p.Name = new Uri(p.Server).Host;
                    if (kind.SelectedItem is SwitchDb.Choice choice) p.SwitchId = choice.Id;
                    else
                    {
                        var key = secret.Password.Trim();
                        if (key == "" && previous?.SwitchId == null && previous?.Server == p.Server) key = previous.Key();
                        if (key == "" || p.Name.Contains(key) || p.Server.Contains(key) || p.Route.Contains(key)
                            || p.Field.Contains(key) || p.Limit.Contains(key))
                            throw new InvalidDataException("请只在密钥栏中填写密钥");
                        p.SetKey(key);
                    }
                    await Sources.Fetch(p);
                    if (IsVisible) { Result = p; DialogResult = true; }
                }
                catch (InvalidDataException e) { message.Foreground = Brushes.Orange; message.Text = e.Message; }
                catch { message.Foreground = Brushes.Orange; message.Text = "无法验证，请检查地址、网络与密钥"; }
                finally { form.IsEnabled = true; }
            };
            form.Children.Add(save);

            if (previous != null)
            {
                var remove = new Button { Content = "移除此环配置", Margin = new Thickness(0, 8, 0, 0) };
                FluentTheme.MakeDanger(remove);
                remove.Click += delegate {
                    if (MessageBox.Show(this, "断开此环并保留历史记录？", Title, MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                        DialogResult = true;
                };
                form.Children.Add(remove);
            }
        }

        static StackPanel Card() => new StackPanel();

        static Border WrapCard(UIElement child)
        {
            return new Border
            {
                Background = FluentTheme.CardBrush,
                BorderBrush = FluentTheme.CardBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 14, 14),
                Child = child
            };
        }

        static TextBlock SectionLabel(string text, double topMargin = 0)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                Foreground = FluentTheme.SubtleTextBrush,
                Margin = new Thickness(0, topMargin, 0, 5)
            };
        }

        void Add(string text, Control element, double topMargin = 10)
        {
            network.Children.Add(SectionLabel(text, topMargin));
            network.Children.Add(element);
        }
    }
}
