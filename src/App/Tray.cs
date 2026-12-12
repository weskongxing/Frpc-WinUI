using Forms = System.Windows.Forms;
using Microsoft.UI.Windowing;
using Microsoft.Win32;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    Forms.NotifyIcon? tray;
    bool exiting;
    void SetupTray()
    {
        var win = MainWindow.Current;
        var app = win.AppWindow;
        try
        {
            var context = new Forms.ContextMenuStrip();
            void Item(string text, Action run) => context.Items.Add(text, null, (_, _) => DispatcherQueue.TryEnqueue(() => { if (locked && text != "显示主窗口") { app.Show(); win.Activate(); return; } run(); }));
            void Show()
            {
                app.Show();
                if (app.Presenter is OverlappedPresenter op) op.Restore();
                win.Activate();
            }
            Item("显示主窗口", Show);
            Item("全部启动", () => { foreach (var f in prefs.Files) Start(f); });
            Item("全部停止", () => { foreach (var p in active.Values.ToArray()) Stop(p); });
            Item("退出", () => { exiting = true; win.Close(); });
            tray = new Forms.NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
                Text = "Frpc WinUI",
                ContextMenuStrip = context,
                Visible = true
            };
            tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) DispatcherQueue.TryEnqueue(() => Show()); };
            app.Closing += (_, e) =>
            {
                if (!exiting && prefs.CloseTray) { e.Cancel = true; app.Hide(); }
            };
            app.Changed += (_, e) =>
            {
                if (prefs.MinTray && e.DidPresenterChange && app.Presenter is OverlappedPresenter op && op.State == OverlappedPresenterState.Minimized) app.Hide();
            };
            win.Closed += (_, _) => { tray.Dispose(); context.Dispose(); };
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void Switch(string title, string text, bool initial, Action<bool> change)
    {
        var sw = new Microsoft.UI.Xaml.Controls.ToggleSwitch { IsOn = initial };
        sw.Toggled += (_, _) => { try { change(sw.IsOn); Save(); } catch (Exception ex) { Warn(ex.Message); } };
        Row(title, text, sw);
    }
    void Behavior()
    {
        Body.Children.Add(Label("启动和行为", 19));
        const string key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string name = "FrpcWinUI";
        var command = Convert.ToChar(34) + Environment.ProcessPath + Convert.ToChar(34);
        using var reader = Registry.CurrentUser.OpenSubKey(key);
        Switch("开机自启动", "登录 Windows 后启动客户端", reader?.GetValue(name) as string == command, v =>
        {
            using var writer = Registry.CurrentUser.CreateSubKey(key);
            if (v) writer.SetValue(name, command);
            else if (writer.GetValue(name) as string == command) writer.DeleteValue(name, false);
        });
        Switch("静默启动", "启动后隐藏到系统托盘", prefs.Silent, v => prefs.Silent = v);
        Switch("自动连接", "启动已标记为自动启动的实例", prefs.AutoConnect, v => prefs.AutoConnect = v);
        Switch("最小化到系统托盘", "隐藏任务栏按钮并保留后台连接", prefs.MinTray, v => prefs.MinTray = v);
        Switch("关闭主窗口时最小化到托盘", "从托盘菜单选择退出以停止运行", prefs.CloseTray, v => prefs.CloseTray = v);
    }
}
