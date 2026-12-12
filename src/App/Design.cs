using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Composition;
using Windows.UI;
using WinRT;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    DesktopAcrylicController? thin;
    SystemBackdropConfiguration? config;
    void ApplyThin()
    {
        thin?.Dispose(); thin = null;
        if (prefs.Material != 3 || !DesktopAcrylicController.IsSupported()) return;
        config = new() { IsInputActive = true };
        thin = new() { Kind = DesktopAcrylicKind.Thin };
        thin.AddSystemBackdropTarget(MainWindow.Current.As<ICompositionSupportsSystemBackdrop>());
        thin.SetSystemBackdropConfiguration(config); SyncTheme();
    }
    void SyncTheme()
    {
        if (config != null) config.Theme = ActualTheme == ElementTheme.Dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light;
    }
    readonly SolidColorBrush accent = new();
    readonly Windows.UI.ViewManagement.UISettings system = new();
    void ApplyAccent()
    {
        var c = prefs.Accent == null ? system.GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent) : Color.FromArgb(255, (byte)(prefs.Accent >> 16), (byte)(prefs.Accent >> 8), (byte)prefs.Accent);
        accent.Color = c;
        var res = Application.Current.Resources;
        foreach (var key in new[] { "AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush", "AccentTextFillColorPrimaryBrush", "AccentFillColorSelectedTextBackgroundBrush" })
        {
            if (res.TryGetValue(key, out var b) && b is SolidColorBrush brush) brush.Color = c;
        }
        if (res.TryGetValue("TextOnAccentFillColorPrimaryBrush", out var text) && text is SolidColorBrush fg)
            fg.Color = c.R * 299 + c.G * 587 + c.B * 114 > 150000 ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White;
    }
    static ToggleSwitch CompactSwitch(bool value) => new()
    {
        IsOn = value,
        OnContent = null,
        OffContent = null,
        MinWidth = 0,
        Width = 44,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Right
    };
    async void Customize()
    {
        var picker = new ColorPicker { Color = accent.Color, IsAlphaEnabled = false, IsHexInputVisible = true };
        var follow = CompactSwitch(prefs.Accent == null);
        picker.IsEnabled = !follow.IsOn;
        follow.Toggled += (_, _) => picker.IsEnabled = !follow.IsOn;
        var panel = new StackPanel { Spacing = 8 }; panel.Children.Add(picker); var row = new Grid(); row.Children.Add(Label("跟随系统")); row.Children.Add(follow); panel.Children.Add(row);
        var d = Dialog("强调色", new ScrollViewer { Content = panel, MaxHeight = 490 }, "应用");
        var result = await d.ShowAsync();
        if (result == ContentDialogResult.None) return;
        var c = picker.Color;
        prefs.Accent = !follow.IsOn ? (c.R << 16) | (c.G << 8) | c.B : null;
        Save(); ApplyAccent(); Render();
    }
    void Icon(Grid grid, string title, string detail)
    {
        var glyph = title switch
        {
            "静默启动" => "\uE708",
            "自动连接" => "\uE701",
            "界面语言" => "\uE774",
            "应用锁" => "\uEA18",
            "管理主密码" => "\uE8D7",
            "空闲锁定" => "\uE823",
            "立即锁定" => "\uE72E",
            "Frpc WinUI  ·  0.9.0" => "\uE895",
            "主题" => "\uE790",
            "窗口材质" => "\uE91F",
            "强调色" => "\uE771",
            "开机自启动" => "\uE7E8",
            "首页横幅" => "\uE80F",
            "主密码" => "\uE72E",
            "最小化到系统托盘" => "\uE921",
            "关闭主窗口时最小化到托盘" => "\uE8BB",
            _ => detail.Contains("cloudflared") ? "\uE753" : "\uE968"
        };
        var icon = new FontIcon { Glyph = glyph, FontSize = 20, Foreground = accent, Width = 28 };
        grid.Children.Add(icon);
    }
    void GettingStarted(bool servers = false)
    {
        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        string[] titles = [servers ? "新建 frp 服务器" : "新建 frp 隧道", "Cloudflare Tunnel"];
        string[] hints = servers ? ["填写服务器地址和端口", "添加服务器 Token"] : ["选择服务器与代理协议", "选择已保存的服务器"];
        string[] glyphs = ["\uE968", "\uE753"];
        Action[] run = [() => { if (servers) ServerForm(false); else Form(null); }, () => { if (servers) ServerForm(true); else Form(null, true); }];
        for (int i = 0; i < 2; i++)
        {
            grid.ColumnDefinitions.Add(new());
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var panel = new StackPanel { Spacing = 7 };
            panel.Children.Add(new FontIcon { Glyph = glyphs[i], Foreground = accent, FontSize = 23, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 6) });
            panel.Children.Add(Label(titles[i], 17)); var hint = Label(hints[i], 13); hint.Opacity = .76; panel.Children.Add(hint);
            var b = Btn("", run[i]); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.VerticalAlignment = VerticalAlignment.Stretch; b.Padding = new(18); b.CornerRadius = new(8); b.Content = panel; Grid.SetColumn(b, i); grid.Children.Add(b);
        }
        grid.SizeChanged += (_, args) =>
        {
            var small = args.NewSize.Width < 640;
            for (int i = 0; i < 2; i++)
            {
                Grid.SetColumn((FrameworkElement)grid.Children[i], small ? 0 : i); Grid.SetColumnSpan((FrameworkElement)grid.Children[i], small ? 2 : 1);
                Grid.SetRow((FrameworkElement)grid.Children[i], small ? i : 0);
            }
        };
        Body.Children.Add(grid);
    }
    void Categories()
    {
        var groups = Body.Children.OfType<TextBlock>().Where(t => t.FontSize == 19).ToArray();
        foreach (var header in groups.Skip(1)) header.Margin = new(0, 18, 0, 4);
        var box = new ComboBox { PlaceholderText = locale == 2 ? "Jump to section" : L("跳转到分类"), ItemsSource = groups.Select(t => t.Text).ToArray(), MinWidth = 145 };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex < 0) return;
            var point = groups[box.SelectedIndex].TransformToVisual(Body).TransformPoint(new(0, 0));
            Scroller.ChangeView(null, Math.Max(0, point.Y - 10), null);
        };
        Tools.Children.Add(box);
    }
    void Hero(Grid banner)
    {
        var art = (FrameworkElement)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
        <Viewbox xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Width="270" Height="125" HorizontalAlignment="Right" Opacity="0.95">
         <Canvas Width="270" Height="125">
          <Path Data="M4,92 L98,44 166,79 260,32 M98,44 L98,8 M166,79 L166,119 M166,79 L245,118" Stroke="#68D9FA" StrokeThickness="1.5" StrokeDashArray="4 3"/>
          <Path Data="M36,59 L98,27 160,59 98,91 Z M36,69 L98,101 160,69" Fill="#2739CAFF" Stroke="#557FE6FF"/>
          <Path Data="M64,43 L98,26 132,43 132,63 98,81 64,63 Z" Fill="#3085CA"/>
          <Path Data="M64,43 L98,60 98,81 64,63 Z" Fill="#53C4F8"/>
          <Path Data="M64,43 L98,26 132,43 98,60 Z" Fill="#AAF4FF"/>
          <Path Data="M78,44 L98,34 118,44 98,54 Z" Fill="#317CE4"/>
          <Path Data="M107,65 L125,56" Stroke="White" StrokeThickness="3"/>
          <Path Data="M164,68 C148,68 148,48 161,47 C164,21 193,17 203,38 C228,34 234,68 210,68 Z" Fill="#D2FBFF"/>
          <Path Data="M174,52 L187,39 200,52 M187,40 L187,61" Stroke="#1882D2" StrokeThickness="4"/>
          <Ellipse Canvas.Left="11" Canvas.Top="84" Width="8" Height="8" Fill="#74F6DC"/>
          <Ellipse Canvas.Left="237" Canvas.Top="111" Width="8" Height="8" Fill="#74F6DC"/>
         </Canvas>
        </Viewbox>
        """);
        art.Margin = new(0, 0, 60, 0); banner.Children.Add(art);
        banner.SizeChanged += (_, e) => art.Visibility = e.NewSize.Width > 600 ? Visibility.Visible : Visibility.Collapsed;
        var copy = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var caption = Label("FRPC   /   连接概览", 13); caption.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White); caption.Opacity = .82;
        copy.Children.Add(caption); copy.Children.Add(summary); banner.Children.Add(copy);
        var hide = Btn("收起", () => { prefs.Banner = false; Save(); DispatcherQueue.TryEnqueue(Render); });
        hide.VerticalAlignment = VerticalAlignment.Top; hide.HorizontalAlignment = HorizontalAlignment.Right;
        banner.Children.Add(hide);
    }
    readonly TextBlock[] stats = [Label("", 24), Label("", 24), Label("", 24)];
    void Cards()
    {
        var grid = new Grid { ColumnSpacing = 10 };
        var names = new[] { "全部隧道", "运行中", "已停止" };
        for (int i = 0; i < 3; i++)
        {
            grid.ColumnDefinitions.Add(new());
            var card = new StackPanel { Spacing = 7, Background = (Brush)ResourcesOrDefault("CardBackgroundFillColorDefaultBrush"), CornerRadius = new(8), Padding = new(18, 14, 18, 14) };
            var number = stats[i] = Label("", 24);
            card.Children.Add(Label(names[i])); card.Children.Add(number); Grid.SetColumn(card, i); grid.Children.Add(card);
        }
        Body.Children.Add(grid);
        Body.Children.Add(Label("连接隧道", 20));
    }
}
