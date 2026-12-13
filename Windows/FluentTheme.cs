using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace QuotaRings
{
    // Windows 11 Fluent 深色主题与原生标题栏引擎（零外部依赖）
    internal static class FluentTheme
    {
        public static readonly Brush SurfaceBrush = new SolidColorBrush(Color.FromRgb(24, 28, 33));
        public static readonly Brush CardBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
        public static readonly Brush CardBorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
        public static readonly Brush SubtleTextBrush = new SolidColorBrush(Color.FromRgb(172, 185, 194));

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_CAPTION_COLOR = 35;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private static readonly Lazy<ResourceDictionary> DarkDictionary = new Lazy<ResourceDictionary>(BuildResources);

        private static ResourceDictionary BuildResources()
        {
            const string xaml = @"
<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">

    <Style TargetType=""TextBox"">
        <Setter Property=""Background"" Value=""#14FFFFFF"" />
        <Setter Property=""Foreground"" Value=""#FFFFFFFF"" />
        <Setter Property=""CaretBrush"" Value=""#FFFFFFFF"" />
        <Setter Property=""SelectionBrush"" Value=""#FF5AE894"" />
        <Setter Property=""BorderBrush"" Value=""#28FFFFFF"" />
        <Setter Property=""BorderThickness"" Value=""1"" />
        <Setter Property=""Padding"" Value=""10,6"" />
        <Setter Property=""MinHeight"" Value=""34"" />
        <Setter Property=""FontSize"" Value=""13"" />
        <Setter Property=""VerticalContentAlignment"" Value=""Center"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""TextBox"">
                    <Border x:Name=""Bd""
                            Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""8""
                            SnapsToDevicePixels=""True"">
                        <ScrollViewer x:Name=""PART_ContentHost"" Margin=""{TemplateBinding Padding}"" VerticalAlignment=""Center"" />
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""#48FFFFFF"" />
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#1AFFFFFF"" />
                        </Trigger>
                        <Trigger Property=""IsKeyboardFocused"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""#FF5AE894"" />
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#1EFFFFFF"" />
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.45"" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""PasswordBox"">
        <Setter Property=""Background"" Value=""#14FFFFFF"" />
        <Setter Property=""Foreground"" Value=""#FFFFFFFF"" />
        <Setter Property=""CaretBrush"" Value=""#FFFFFFFF"" />
        <Setter Property=""SelectionBrush"" Value=""#FF5AE894"" />
        <Setter Property=""BorderBrush"" Value=""#28FFFFFF"" />
        <Setter Property=""BorderThickness"" Value=""1"" />
        <Setter Property=""Padding"" Value=""10,6"" />
        <Setter Property=""MinHeight"" Value=""34"" />
        <Setter Property=""FontSize"" Value=""13"" />
        <Setter Property=""VerticalContentAlignment"" Value=""Center"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""PasswordBox"">
                    <Border x:Name=""Bd""
                            Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""8""
                            SnapsToDevicePixels=""True"">
                        <ScrollViewer x:Name=""PART_ContentHost"" Margin=""{TemplateBinding Padding}"" VerticalAlignment=""Center"" />
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""#48FFFFFF"" />
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#1AFFFFFF"" />
                        </Trigger>
                        <Trigger Property=""IsKeyboardFocused"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""#FF5AE894"" />
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#1EFFFFFF"" />
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.45"" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""CheckBox"">
        <Setter Property=""Foreground"" Value=""#FFE5ECF0"" />
        <Setter Property=""FontSize"" Value=""12.5"" />
        <Setter Property=""Cursor"" Value=""Hand"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""CheckBox"">
                    <StackPanel Orientation=""Horizontal"" Background=""Transparent"">
                        <Border x:Name=""Box"" Width=""18"" Height=""18"" CornerRadius=""5""
                                Background=""#14FFFFFF"" BorderBrush=""#46FFFFFF"" BorderThickness=""1.2""
                                VerticalAlignment=""Center"">
                            <Path x:Name=""Tick"" Data=""M 0,3.5 L 3,6.5 L 9,0""
                                  Stroke=""#FF091B10"" StrokeThickness=""2""
                                  StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" StrokeLineJoin=""Round""
                                  HorizontalAlignment=""Center"" VerticalAlignment=""Center""
                                  Visibility=""Collapsed"" />
                        </Border>
                        <ContentPresenter Margin=""9,0,0,0"" VerticalAlignment=""Center"" RecognizesAccessKey=""True"" />
                    </StackPanel>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsChecked"" Value=""True"">
                            <Setter TargetName=""Box"" Property=""Background"" Value=""#FF5AE894"" />
                            <Setter TargetName=""Box"" Property=""BorderBrush"" Value=""#FF5AE894"" />
                            <Setter TargetName=""Tick"" Property=""Visibility"" Value=""Visible"" />
                        </Trigger>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Box"" Property=""BorderBrush"" Value=""#80FFFFFF"" />
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Opacity"" Value=""0.45"" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""ComboBoxItem"">
        <Setter Property=""Foreground"" Value=""#FFFFFFFF"" />
        <Setter Property=""Background"" Value=""Transparent"" />
        <Setter Property=""Padding"" Value=""10,7"" />
        <Setter Property=""FontSize"" Value=""13"" />
        <Setter Property=""Cursor"" Value=""Hand"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ComboBoxItem"">
                    <Border x:Name=""ItemBd"" Background=""{TemplateBinding Background}""
                            CornerRadius=""6"" Padding=""{TemplateBinding Padding}"" Margin=""0,1"">
                        <Grid>
                            <Border x:Name=""Indicator"" Width=""3"" Height=""14"" CornerRadius=""1.5""
                                    Background=""#FF5AE894"" HorizontalAlignment=""Left""
                                    Margin=""-6,0,0,0"" Visibility=""Collapsed"" />
                            <ContentPresenter VerticalAlignment=""Center"" />
                        </Grid>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsHighlighted"" Value=""True"">
                            <Setter TargetName=""ItemBd"" Property=""Background"" Value=""#1EFFFFFF"" />
                        </Trigger>
                        <Trigger Property=""IsSelected"" Value=""True"">
                            <Setter TargetName=""ItemBd"" Property=""Background"" Value=""#285AE894"" />
                            <Setter TargetName=""Indicator"" Property=""Visibility"" Value=""Visible"" />
                            <Setter Property=""Foreground"" Value=""#FFA2F4C2"" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""ComboBox"">
        <Setter Property=""Foreground"" Value=""#FFFFFFFF"" />
        <Setter Property=""Background"" Value=""#18FFFFFF"" />
        <Setter Property=""BorderBrush"" Value=""#2CFFFFFF"" />
        <Setter Property=""BorderThickness"" Value=""1"" />
        <Setter Property=""FontSize"" Value=""13"" />
        <Setter Property=""Cursor"" Value=""Hand"" />
        <Setter Property=""SnapsToDevicePixels"" Value=""True"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ComboBox"">
                    <Grid>
                        <ToggleButton x:Name=""ToggleButton"" Focusable=""False"" ClickMode=""Press""
                                      IsChecked=""{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"">
                            <ToggleButton.Template>
                                <ControlTemplate TargetType=""ToggleButton"">
                                    <Border x:Name=""BtnBd"" CornerRadius=""8""
                                            Background=""#16FFFFFF"" BorderBrush=""#2CFFFFFF"" BorderThickness=""1""
                                            MinHeight=""34"">
                                        <Path Data=""M 0,0 L 4.5,4.5 L 9,0""
                                              Stroke=""#CCFFFFFF"" StrokeThickness=""1.5""
                                              StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" StrokeLineJoin=""Round""
                                              HorizontalAlignment=""Right"" VerticalAlignment=""Center""
                                              Margin=""0,0,12,0"" />
                                    </Border>
                                    <ControlTemplate.Triggers>
                                        <Trigger Property=""IsMouseOver"" Value=""True"">
                                            <Setter TargetName=""BtnBd"" Property=""Background"" Value=""#22FFFFFF"" />
                                            <Setter TargetName=""BtnBd"" Property=""BorderBrush"" Value=""#48FFFFFF"" />
                                        </Trigger>
                                        <Trigger Property=""IsChecked"" Value=""True"">
                                            <Setter TargetName=""BtnBd"" Property=""BorderBrush"" Value=""#FF5AE894"" />
                                            <Setter TargetName=""BtnBd"" Property=""Background"" Value=""#1EFFFFFF"" />
                                        </Trigger>
                                    </ControlTemplate.Triggers>
                                </ControlTemplate>
                            </ToggleButton.Template>
                        </ToggleButton>
                        <ContentPresenter x:Name=""ContentSite"" IsHitTestVisible=""False""
                                          Content=""{TemplateBinding SelectionBoxItem}""
                                          ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}""
                                          ContentTemplateSelector=""{TemplateBinding ItemTemplateSelector}""
                                          Margin=""11,0,32,0"" VerticalAlignment=""Center"" HorizontalAlignment=""Left"" />
                        <Popup x:Name=""Popup"" Placement=""Bottom"" VerticalOffset=""4""
                               IsOpen=""{TemplateBinding IsDropDownOpen}""
                               AllowsTransparency=""True"" Focusable=""False"" PopupAnimation=""Slide"">
                            <Border MinWidth=""{TemplateBinding ActualWidth}""
                                    MaxHeight=""{TemplateBinding MaxDropDownHeight}""
                                    CornerRadius=""10"" Background=""#F721262D""
                                    BorderBrush=""#36FFFFFF"" BorderThickness=""1"" Padding=""5"">
                                <ScrollViewer SnapsToDevicePixels=""True"" VerticalScrollBarVisibility=""Auto"">
                                    <StackPanel IsItemsHost=""True"" KeyboardNavigation.DirectionalNavigation=""Contained"" />
                                </ScrollViewer>
                            </Border>
                        </Popup>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Opacity"" Value=""0.45"" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""Button"">
        <Setter Property=""Foreground"" Value=""#FFFFFFFF"" />
        <Setter Property=""Background"" Value=""#1CFFFFFF"" />
        <Setter Property=""BorderBrush"" Value=""#2EFFFFFF"" />
        <Setter Property=""BorderThickness"" Value=""1"" />
        <Setter Property=""Padding"" Value=""14,8"" />
        <Setter Property=""FontSize"" Value=""13"" />
        <Setter Property=""FontWeight"" Value=""Medium"" />
        <Setter Property=""Cursor"" Value=""Hand"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""Bd""
                            Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""9""
                            Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center"" />
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#2CFFFFFF"" />
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#14FFFFFF"" />
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.42"" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""PrimaryButtonStyle"" TargetType=""Button"">
        <Setter Property=""Foreground"" Value=""#FF081A10"" />
        <Setter Property=""Background"" Value=""#FF5AE894"" />
        <Setter Property=""BorderThickness"" Value=""0"" />
        <Setter Property=""Padding"" Value=""16,9"" />
        <Setter Property=""FontSize"" Value=""13"" />
        <Setter Property=""FontWeight"" Value=""SemiBold"" />
        <Setter Property=""Cursor"" Value=""Hand"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""Bd""
                            Background=""{TemplateBinding Background}""
                            CornerRadius=""9""
                            Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center"" />
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#FF78F0A8"" />
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#FF46D07E"" />
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.45"" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""DangerButtonStyle"" TargetType=""Button"">
        <Setter Property=""Foreground"" Value=""#FFFF8882"" />
        <Setter Property=""Background"" Value=""#24FF534B"" />
        <Setter Property=""BorderBrush"" Value=""#44FF534B"" />
        <Setter Property=""BorderThickness"" Value=""1"" />
        <Setter Property=""Padding"" Value=""14,8"" />
        <Setter Property=""FontSize"" Value=""12.5"" />
        <Setter Property=""FontWeight"" Value=""Medium"" />
        <Setter Property=""Cursor"" Value=""Hand"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""Bd""
                            Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""9""
                            Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center"" />
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#3EFF534B"" />
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#1CFF534B"" />
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.45"" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""ScrollBar"">
        <Setter Property=""Width"" Value=""6"" />
        <Setter Property=""MinWidth"" Value=""6"" />
        <Setter Property=""Background"" Value=""Transparent"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ScrollBar"">
                    <Grid Background=""Transparent"">
                        <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType=""Thumb"">
                                            <Border Background=""#3CFFFFFF"" CornerRadius=""3"" Margin=""1,2"" />
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""FluentMenuSeparator"" TargetType=""Separator"">
        <Setter Property=""Margin"" Value=""8,4"" />
        <Setter Property=""Height"" Value=""1"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Separator"">
                    <Border Height=""1"" Background=""#20FFFFFF"" />
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""FluentMenuItem"" TargetType=""MenuItem"">
        <Setter Property=""Foreground"" Value=""#FFF2F6F8"" />
        <Setter Property=""FontSize"" Value=""12.5"" />
        <Setter Property=""Padding"" Value=""8,6"" />
        <Setter Property=""Cursor"" Value=""Hand"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""MenuItem"">
                    <Border x:Name=""Bd"" CornerRadius=""6"" Background=""Transparent"" Margin=""0,1"" Padding=""{TemplateBinding Padding}"">
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width=""20"" />
                                <ColumnDefinition Width=""*"" />
                                <ColumnDefinition Width=""18"" />
                            </Grid.ColumnDefinitions>
                            <Path x:Name=""CheckMark"" Grid.Column=""0"" Data=""M 2,6 L 5,9.5 L 11,3""
                                  Stroke=""#FF5AE894"" StrokeThickness=""1.8""
                                  StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" StrokeLineJoin=""Round""
                                  VerticalAlignment=""Center"" HorizontalAlignment=""Center"" Visibility=""Collapsed"" />
                            <ContentPresenter Grid.Column=""1"" ContentSource=""Header"" VerticalAlignment=""Center"" RecognizesAccessKey=""True"" />
                            <Path x:Name=""Arrow"" Grid.Column=""2"" Data=""M 0,0 L 4,4 L 0,8""
                                  Stroke=""#99FFFFFF"" StrokeThickness=""1.4""
                                  StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" StrokeLineJoin=""Round""
                                  VerticalAlignment=""Center"" HorizontalAlignment=""Right"" Visibility=""Collapsed"" />
                            <Popup x:Name=""PART_Popup"" AllowsTransparency=""True"" Placement=""Right"" HorizontalOffset=""4""
                                   IsOpen=""{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}""
                                   Focusable=""False"" PopupAnimation=""Fade"">
                                <Border CornerRadius=""11"" Background=""#F51D2228"" BorderBrush=""#34FFFFFF"" BorderThickness=""1"" Padding=""5"">
                                    <StackPanel IsItemsHost=""True"" KeyboardNavigation.DirectionalNavigation=""Cycle"" />
                                </Border>
                            </Popup>
                        </Grid>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsChecked"" Value=""True"">
                            <Setter TargetName=""CheckMark"" Property=""Visibility"" Value=""Visible"" />
                        </Trigger>
                        <Trigger Property=""Role"" Value=""SubmenuHeader"">
                            <Setter TargetName=""Arrow"" Property=""Visibility"" Value=""Visible"" />
                        </Trigger>
                        <Trigger Property=""IsHighlighted"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#20FFFFFF"" />
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Foreground"" Value=""#70FFFFFF"" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""FluentContextMenu"" TargetType=""ContextMenu"">
        <Setter Property=""SnapsToDevicePixels"" Value=""True"" />
        <Setter Property=""OverridesDefaultStyle"" Value=""True"" />
        <Setter Property=""HasDropShadow"" Value=""False"" />
        <Setter Property=""Background"" Value=""Transparent"" />
        <Setter Property=""FontFamily"" Value=""Segoe UI, Microsoft YaHei UI"" />
        <Setter Property=""ItemContainerStyle"" Value=""{StaticResource FluentMenuItem}"" />
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ContextMenu"">
                    <Border CornerRadius=""12"" Background=""#F51D2228"" BorderBrush=""#34FFFFFF"" BorderThickness=""1"" Padding=""5"">
                        <StackPanel IsItemsHost=""True"" KeyboardNavigation.DirectionalNavigation=""Cycle"" />
                    </Border>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>";
            return (ResourceDictionary)XamlReader.Parse(xaml);
        }

        public static void ApplyChrome(Window window)
        {
            window.Background = SurfaceBrush;
            window.Foreground = Brushes.White;
            window.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            window.Resources.MergedDictionaries.Add(DarkDictionary.Value);

            window.SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(window).Handle;
                    int dark = 1;
                    if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
                        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref dark, sizeof(int));

                    int round = 2;
                    DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

                    int caption = 0x00211C18; // BGR -> #181C21 与 SurfaceBrush 无缝融为一体
                    DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));

                    int border = 0x003D352E;
                    DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
            };
        }

        public static void MakePrimary(Button button)
        {
            button.Style = (Style)DarkDictionary.Value["PrimaryButtonStyle"];
        }

        public static void MakeDanger(Button button)
        {
            button.Style = (Style)DarkDictionary.Value["DangerButtonStyle"];
        }

        public static void StyleContextMenu(ContextMenu menu)
        {
            menu.Style = (Style)DarkDictionary.Value["FluentContextMenu"];
            ApplyMenuChildren(menu.Items);
        }

        private static void ApplyMenuChildren(ItemCollection items)
        {
            var sepStyle = (Style)DarkDictionary.Value["FluentMenuSeparator"];
            var itemStyle = (Style)DarkDictionary.Value["FluentMenuItem"];
            foreach (object obj in items)
            {
                if (obj is Separator sep)
                {
                    sep.Style = sepStyle;
                }
                else if (obj is MenuItem item)
                {
                    item.Style = itemStyle;
                    if (item.HasItems) ApplyMenuChildren(item.Items);
                }
            }
        }
    }
}
