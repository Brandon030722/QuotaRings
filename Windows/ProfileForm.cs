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
        readonly CheckBox apiHeader = new CheckBox { Content = "使用 x-api-key 认证" };
        readonly TextBlock message = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 7) };
        readonly StackPanel form = new StackPanel { Margin = new Thickness(22) };
        readonly StackPanel network = new StackPanel();
        readonly Profile previous;
        public Profile Result;

        public ProfileForm(Profile profile)
        {
            previous = profile;
            Title = "Quota Rings · 配置数据来源";
            Width = 430;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height - 24;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromRgb(239, 242, 246));
            Content = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            kind.ItemsSource = new[] { "自定义网关", "DeepSeek", "OpenRouter", "Codex · 本机日志" };
            kind.SelectedIndex = profile != null && profile.Local ? 3 : 0;
            form.Children.Add(kind);
            form.Children.Add(network);
            mode.ItemsSource = new[] { "自动识别", "剩余百分比（0–100）", "已用 / 总额", "剩余 / 总额", "余额 · 人民币", "余额 · 美元" };
            mode.SelectedIndex = 0;
            Add("名称", name);
            Add("HTTPS 地址", address);
            Add("API 密钥 · 同地址留空可沿用已保存密钥", secret);
            network.Children.Add(apiHeader);
            Add("读取方式", mode);
            Add("查询路径 · 自动识别时可留空", route);
            Add("数值字段 · 例如 data.spent", field);
            Add("总额字段或固定数字 · 例如 data.limit", limit);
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
            network.Visibility = kind.SelectedIndex == 3 ? Visibility.Collapsed : Visibility.Visible;
            kind.SelectionChanged += delegate {
                int i = kind.SelectedIndex;
                network.Visibility = i == 3 ? Visibility.Collapsed : Visibility.Visible;
                name.Text = i == 1 ? "DeepSeek" : i == 2 ? "OpenRouter" : "";
                address.Text = i == 1 ? "https://api.deepseek.com" : i == 2 ? "https://openrouter.ai" : "";
                route.Text = i == 1 ? "/user/balance" : i == 2 ? "/api/v1/credits" : "";
                secret.Clear(); mode.SelectedIndex = 0; apiHeader.IsChecked = false;
            };
            form.Children.Add(message);
            var save = new Button { Content = "测试并保存", Padding = new Thickness(8), IsDefault = true };
            save.Click += async delegate {
                if (kind.SelectedIndex == 3) { Result = new Profile { Name = "Codex", Local = true }; DialogResult = true; return; }
                form.IsEnabled = false;
                message.Text = "正在查询额度…";
                try
                {
                    var p = new Profile { Name = name.Text.Trim(), Route = route.Text.Trim(), Server = Sources.Normalize(address.Text),
                        Mode = mode.SelectedIndex, Field = field.Text.Trim(), Limit = limit.Text.Trim(), ApiHeader = apiHeader.IsChecked == true };
                    if (p.Name == "") p.Name = new Uri(p.Server).Host;
                    var key = secret.Password.Trim();
                    if (key == "" && previous != null && previous.Server == p.Server) key = previous.Key();
                    if (key == "" || p.Name.Contains(key) || p.Server.Contains(key) || p.Route.Contains(key)
                        || p.Field.Contains(key) || p.Limit.Contains(key))
                        throw new InvalidDataException("请只在密钥栏中填写密钥");
                    p.SetKey(key);
                    await Sources.Fetch(p);
                    if (IsVisible) { Result = p; DialogResult = true; }
                }
                catch (InvalidDataException e) { message.Text = e.Message; }
                catch { message.Text = "无法验证，请检查地址、网络与密钥"; }
                finally { form.IsEnabled = true; }
            };
            form.Children.Add(save);
            if (previous != null)
            {
                var remove = new Button { Content = "移除此环配置", Margin = new Thickness(0, 8, 0, 0) };
                remove.Click += delegate {
                    if (MessageBox.Show("断开此环并保留历史记录？", Title, MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                        DialogResult = true;
                };
                form.Children.Add(remove);
            }
        }

        void Add(string text, Control element)
        {
            network.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0, 7, 0, 2) });
            element.Padding = new Thickness(5);
            network.Children.Add(element);
        }
    }
}
