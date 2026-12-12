using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Composition.SystemBackdrops;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace FrpcWinUI;

public sealed partial class MainPage : Page
{
    static readonly string Root = AppContext.BaseDirectory;
    static readonly string Data = Path.Combine(Root, "data");
    static readonly string Settings = Path.Combine(Data, "settings.json");
    readonly Dictionary<string, RuntimeFile> pendingFiles = new();
    readonly Dictionary<string, Process> active = new();
    readonly Queue<string> logs = new();
    readonly Dictionary<string, TextBlock> states = new();
    TextBlock summary = Label("", 26);
    readonly TextBlock console = Label("", 13);
    string tab = "首页";
    class Options
    {
        public Dictionary<string, string> Names { get; set; } = new();
        public bool Silent { get; set; }
        public bool AutoConnect { get; set; } = true;
        public bool MinTray { get; set; }
        public bool CloseTray { get; set; } = true; public bool Banner { get; set; } = true;
        public HashSet<string> Auto { get; set; } = new();
        public Dictionary<string, string> Versions { get; set; } = new();
        public int? Accent { get; set; }
        public int IdleMinutes { get; set; } = 5;
        public int Language { get; set; }
        public int Theme { get; set; }
        public int Material { get; set; }
        public List<string> Files { get; set; } = new();
    }
    Options prefs = new();
    bool writable;
    public MainPage()
    {
        InitializeComponent();
        try
        {
            Directory.CreateDirectory(Data);
            if (File.Exists(Settings)) prefs = JsonSerializer.Deserialize<Options>(File.ReadAllText(Settings)) ?? new();
            Cleanup(); writable = true;
        }
        catch (Exception ex) { Warn(ex.Message); }
        Appearance();
        ApplyAccent(); ActualThemeChanged += (_, _) => { SyncTheme(); ApplyAccent(); };
        system.ColorValuesChanged += (_, _) => DispatcherQueue.TryEnqueue(ApplyAccent);
        MainWindow.Current.Closed += (_, _) => thin?.Dispose();
        var back = new Stack<object>(); object? last = null; bool returning = false;
        Nav.BackRequested += (_, _) => { if (back.Count > 0) { returning = true; Nav.SelectedItem = back.Pop(); } };
        SetupTray(); Localize(); Nav.SelectionChanged += (_, e) =>
        {
            if (!returning && last != null && last != e.SelectedItem) back.Push(last);
            returning = false; last = e.SelectedItem; Nav.IsBackEnabled = back.Count > 0;
            tab = e.IsSettingsSelected ? "设置" : (e.SelectedItem as NavigationViewItem)?.Tag?.ToString() ?? "首页";
            DispatcherQueue.TryEnqueue(Render);
        };
        Nav.SelectedItem = Nav.MenuItems[0];
        Loaded += (_, _) => { Watch(); if (prefs.Silent && tray != null) DispatcherQueue.TryEnqueue(() => MainWindow.Current.AppWindow.Hide()); try { Healthy(); } catch (Exception ex) { Warn(ex.Message); } };
        MainWindow.Current.Closed += (_, _) => { exiting = true; StopDiscovery(); foreach (var p in active.Values.ToArray()) Stop(p); foreach (var file in pendingFiles.Values) file.Dispose(); };
    }
    void Warn(string msg) { Notice.Message = L(msg); Notice.IsOpen = true; }
    void Save()
    {
        if (!writable) { Warn("无法保存，请检查 data 目录与设置文件。"); return; }
        try
        {
            File.WriteAllText(Settings + ".tmp", JsonSerializer.Serialize(prefs));
            File.Move(Settings + ".tmp", Settings, true);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    static TextBlock Label(string s, double size = 14) => new() { Text = L(s), FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    static Button Btn(string s, Action a, bool accent = false)
    {
        var b = new Button { Content = L(s), VerticalAlignment = VerticalAlignment.Center };
        if (accent) b.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        b.Click += (_, _) => a(); return b;
    }
    void Row(string title, string detail, FrameworkElement control)
    {
        var grid = new Grid { Padding = new Thickness(16), ColumnSpacing = 12, CornerRadius = new CornerRadius(7), Background = (Brush)ResourcesOrDefault("CardBackgroundFillColorDefaultBrush") };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Icon(grid, title, detail);
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(Label(title, 16));
        var desc = Label(detail, 12); desc.Opacity = .75; stack.Children.Add(desc);
        Grid.SetColumn(stack, 1); grid.Children.Add(stack); Grid.SetColumn(control, 2); grid.Children.Add(control); Body.Children.Add(grid);
    }
    object ResourcesOrDefault(string key) => Application.Current.Resources[key];
    void Appearance()
    {
        ((FrameworkElement)MainWindow.Current.Content).RequestedTheme = (ElementTheme)prefs.Theme;
        thin?.Dispose(); thin = null;
        MainWindow.Current.SystemBackdrop = prefs.Material switch
        {
            0 or 1 when MicaController.IsSupported() => new MicaBackdrop { Kind = prefs.Material == 1 ? MicaKind.BaseAlt : MicaKind.Base },
            2 when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
            _ => null
        }; ApplyThin();
    }
    void Pick(string title, string desc, string[] choices, int index, Action<int> change)
    {
        var box = new ComboBox { ItemsSource = choices.Select(L).ToArray(), SelectedIndex = index, MinWidth = 130, VerticalAlignment = VerticalAlignment.Center };
        box.SelectionChanged += (_, _) => { change(box.SelectedIndex); Save(); Appearance(); };
        Row(title, desc, box);
    }
    void Render()
    {
        StopDiscovery(); Heading.Text = L(tab); Tools.Children.Clear(); Body.Children.Clear(); states.Clear(); buttons.Clear(); Scroller.ChangeView(null, 0, null);
        if (tab == "设置")
        {
            Body.Children.Add(Label("版本和更新", 19)); Row("Frpc WinUI  ·  0.0.1", "GitHub Releases   /   Windows x64", Btn("检查更新", CheckUpdate)); Behavior(); Security();
            Row("主密码", Protected ? (master == null ? "已加密 · 等待解锁" : "已解锁 · 停止全部实例后可锁定") : "便携明文存储，启用后加密配置文件", master == null ? Btn(Protected ? "解锁" : "启用", Unlock) : Btn("锁定", Lock));
            if (master != null) Row("管理主密码", "更改密码或恢复为便携明文存储", Btn("管理", ChangeMaster));
            Body.Children.Add(Label("外观和布局", 19));
            Pick("界面语言", "切换界面显示语言", ["简体中文", "繁體中文", "English"], prefs.Language, v => { prefs.Language = v; Localize(); DispatcherQueue.TryEnqueue(Render); });
            Pick("主题", "应用的显示模式", ["跟随系统", "浅色", "深色"], prefs.Theme, v => prefs.Theme = v);
            Pick("窗口材质", "系统不支持时使用纯色", ["Mica", "Mica Alt", "亚克力", "细亚克力", "纯色"], prefs.Material, v => prefs.Material = v);
            Row("强调色", prefs.Accent == null ? "跟随系统" : "#" + prefs.Accent.Value.ToString("X6"), Btn("选择颜色", Customize, true));
            var sw = new ToggleSwitch { IsOn = prefs.Banner };
            sw.Toggled += (_, _) => { prefs.Banner = sw.IsOn; Save(); };
            Row("首页横幅", "显示运行概况", sw); Categories(); return;
        }
        if (tab == "内核") { try { Engines(); } catch (Exception ex) { Warn(ex.Message); } return; }
        if (tab == "关于") { Body.Children.Add(Label("Frpc WinUI   0.0.1", 22)); Body.Children.Add(Label("Windows x64   ·   开发预览")); return; }
        if (tab == "日志")
        {
            Journal(); return;
        }
        if (Protected && master == null) { Row("配置已锁定", "解锁后才能启动和编辑实例", Btn("解锁", Unlock, true)); return; }
        if (tab == "代理") { try { Proxies(); } catch (Exception ex) { Warn(ex.Message); } return; }
        if (tab == "发现") { Discover(); return; }
        if (tab == "实例")
        {
            Tools.Children.Add(Btn("新建 frpc", () => Form(null)));
            Tools.Children.Add(Btn("Cloudflare", () => Form(null, true)));
        }
        Tools.Children.Add(Btn("导入配置", Import, true));
        if (tab == "首页")
        {
            Tools.Children.Add(Btn("全部启动", () => { foreach (var f in prefs.Files) Start(f); }));
            Tools.Children.Add(Btn("全部停止", () => { foreach (var p in active.Values.ToArray()) Stop(p); }));
            if (prefs.Banner)
            {
                var banner = new Grid { Padding = new Thickness(24, 32, 24, 32), CornerRadius = new CornerRadius(9) };
                var bg = new LinearGradientBrush { EndPoint = new Windows.Foundation.Point(1, 0.5) };
                bg.GradientStops.Add(new() { Color = Windows.UI.Color.FromArgb(255, 14, 55, 69) });
                bg.GradientStops.Add(new() { Offset = 1, Color = Windows.UI.Color.FromArgb(255, 36, 75, 127) });
                banner.Background = bg;
                summary = Label("", 26); summary.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
                Hero(banner); Body.Children.Add(banner);
            }
            else Tools.Children.Add(Btn("展开", () => { prefs.Banner = true; Save(); DispatcherQueue.TryEnqueue(Render); }));
            Cards();
        }
        if (prefs.Files.Count == 0) GettingStarted();
        foreach (var f in prefs.Files)
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            states[f] = Label(""); actions.Children.Add(states[f]);
            if (tab == "实例") Actions(f, actions);
            actions.Children.Add(buttons[f] = Btn("启动", () => { if (active.TryGetValue(f, out var proc)) Stop(proc); else Start(f); }));
            Row(NameOf(f), Engine(f) + "   ·   " + prefs.Versions.GetValueOrDefault(f, "默认") + (prefs.Auto.Contains(f) ? "   ·   自动启动" : ""), actions);
        }
        Refresh();
    }
    void Refresh()
    {
        stats[0].Text = prefs.Files.Count.ToString(); stats[1].Text = active.Count.ToString(); stats[2].Text = (prefs.Files.Count - active.Count).ToString();
        summary.Text = prefs.Files.Count == 0 ? (locale == 2 ? "Create your first connection" : L("创建第一个连接")) : locale == 2 ? $"{active.Count} running   /   {prefs.Files.Count} instances" : L($"{active.Count} 个进程运行中    /    {prefs.Files.Count} 个实例");
        foreach (var (id, button) in buttons) button.Content = L(active.ContainsKey(id) ? "停止" : "启动");
        foreach (var (key, view) in states) view.Text = L(active.ContainsKey(key) ? "运行中" : "已停止");
    }
    async void Import()
    {
        try
        {
            var pick = new FileOpenPicker();
            InitializeWithWindow.Initialize(pick, WindowNative.GetWindowHandle(MainWindow.Current));
            foreach (var ext in new[] { ".toml", ".yaml", ".yml", ".json" }) pick.FileTypeFilter.Add(ext);
            var file = await pick.PickSingleFileAsync(); if (file == null) return;
            var dst = Path.Combine("data", "configs", Guid.NewGuid().ToString("N"), file.Name);
            var path = Path.Combine(Root, dst);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            WriteProfile(dst, File.ReadAllText(file.Path));
            prefs.Files.Add(dst); Save(); Render();
            Warn("已导入主文件副本。若引用其他文件，请在启动前检查相对路径。");
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void Log(string line)
    {
        if (logs.Count >= 500) logs.Dequeue();
        logs.Enqueue(DateTime.Now.ToString("HH:mm:ss") + "   " + line); if (tab == "日志" && live) Filter();
    }
    void Stop(Process proc)
    {
        try { if (!proc.HasExited) proc.Kill(true); } catch (Exception ex) { Warn(ex.Message); }
    }
    void Start(string key)
    {
        if (locked || active.ContainsKey(key)) return;
        RuntimeFile? runtime = null;
        try
        {
            if (Protected && master == null) throw new Exception("请先解锁配置");
            var path = ConfigPath(key);
            if (!File.Exists(Binary(key))) throw new Exception("缺少 " + Engine(key) + " 内核，请先安装。");
            var name = NameOf(key);
            var proc = new Process
            {
                StartInfo = new ProcessStartInfo(Binary(key))
                {
                    WorkingDirectory = Path.GetDirectoryName(path)!,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                },
                EnableRaisingEvents = true
            };
            if (Cloud(key))
            {
                foreach (var a in new[] { "tunnel", "--no-autoupdate", "run" }) proc.StartInfo.ArgumentList.Add(a);
                proc.StartInfo.Environment["TUNNEL_TOKEN"] = ReadProfile(key).Trim();
            }
            else
            {
                runtime = Materialize(key);
                proc.StartInfo.ArgumentList.Add("-c"); proc.StartInfo.ArgumentList.Add(runtime.Path);
            }
            void Line(object _, DataReceivedEventArgs e)
            {
                if (e.Data is string s) DispatcherQueue.TryEnqueue(() => Log(name + "   " + (System.Text.RegularExpressions.Regex.IsMatch(s, "(?i)token|password|secret|authorization|bearer|credential|privatekey|[A-Za-z0-9_=+/]{80,}") ? "[敏感内容已隐藏]" : s)));
            }
            proc.OutputDataReceived += Line; proc.ErrorDataReceived += Line;
            proc.Exited += (_, _) => DispatcherQueue.TryEnqueue(() =>
            {
                if (active.GetValueOrDefault(key) != proc) return;
                runtime?.Dispose(); pendingFiles.Remove(key); active.Remove(key); Log(name + "   已退出 " + proc.ExitCode); proc.Dispose(); Refresh(); if (restart.Remove(key) && !exiting && prefs.Files.Contains(key)) Start(key);
            });
            try
            {
                proc.Start(); active[key] = proc; Log(name + "   正在启动 " + Engine(key));
                if (runtime != null)
                {
                    pendingFiles[key] = runtime;
                    _ = Task.Delay(10000).ContinueWith(_ => runtime.Dispose());
                }
                proc.BeginOutputReadLine(); proc.BeginErrorReadLine(); Refresh();
            }
            catch { if (active.ContainsKey(key)) Stop(proc); else proc.Dispose(); throw; }
        }
        catch (Exception ex) { runtime?.Dispose(); Warn(ex.Message); }
    }
}
