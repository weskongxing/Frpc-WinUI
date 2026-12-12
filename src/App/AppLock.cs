using System.Security.Cryptography;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    static string LockPath => Path.Combine(Data, "app.lock");
    bool locked, initial = true;
    long lastInput = Environment.TickCount64;
    readonly DispatcherTimer idle = new() { Interval = TimeSpan.FromSeconds(5) };
    void Watch()
    {
        PointerPressed += (_, _) => lastInput = Environment.TickCount64;
        PointerMoved += (_, _) => lastInput = Environment.TickCount64;
        KeyDown += (_, _) => lastInput = Environment.TickCount64;
        idle.Tick += (_, _) =>
        {
            if (!locked && prefs.IdleMinutes > 0 && Environment.TickCount64 - lastInput > prefs.IdleMinutes * 60000L && File.Exists(LockPath))
            {
                foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot))
                    if (popup.Child is ContentDialog dialog) dialog.Hide();
                Shield();
            }
        };
        idle.Start();
        MainWindow.Current.Closed += (_, _) => idle.Stop();
        if (File.Exists(LockPath)) Shield(); else { initial = false; AutoStart(); }
    }
    static async Task<bool> Valid(string password)
    {
        var bytes = File.ReadAllBytes(LockPath);
        var key = await Vault.Derive(password, bytes[..16]);
        try { return bytes.Length == 48 && CryptographicOperations.FixedTimeEquals(key, bytes.AsSpan(16)); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
    void Shield()
    {
        locked = true;
        Nav.Visibility = Visibility.Collapsed; Gate.Visibility = Visibility.Visible; GateError.Text = "";
        GatePassword.Password = ""; GatePassword.Focus(FocusState.Programmatic);
    }
    async void Enter(object sender, RoutedEventArgs e)
    {
        if (!locked || !GateButton.IsEnabled) return;
        GateButton.IsEnabled = false;
        try
        {
            if (!await Valid(GatePassword.Password)) { GateError.Text = "应用密码错误"; await Task.Delay(1000); return; }
            GatePassword.Password = ""; locked = false; lastInput = Environment.TickCount64;
            Gate.Visibility = Visibility.Collapsed; Nav.Visibility = Visibility.Visible;
            if (initial) { initial = false; AutoStart(); }
        }
        catch (Exception ex) { GateError.Text = ex.Message; }
        finally { GateButton.IsEnabled = true; }
    }
    async void ConfigureLock()
    {
        try
        {
            bool existing = File.Exists(LockPath);
            var stack = new StackPanel { Spacing = 10 };
            var old = new PasswordBox { Header = "当前应用密码" };
            var next = new PasswordBox { Header = "新应用密码（至少 6 位）" };
            var repeat = new PasswordBox { Header = "确认应用密码" };
            if (existing) stack.Children.Add(old);
            stack.Children.Add(next); stack.Children.Add(repeat);
            var d = Dialog("应用锁", stack);
            if (existing) d.SecondaryButtonText = "移除";
            var result = await d.ShowAsync();
            if (result == ContentDialogResult.None) return;
            if (existing && !await Valid(old.Password)) throw new Exception("当前应用密码错误");
            if (result == ContentDialogResult.Secondary) File.Delete(LockPath);
            else
            {
                if (next.Password.Length < 6 || next.Password != repeat.Password) throw new Exception("新密码长度不足或两次输入不一致");
                var salt = RandomNumberGenerator.GetBytes(16);
                var hash = await Vault.Derive(next.Password, salt);
                File.WriteAllBytes(LockPath + ".tmp", [.. salt, .. hash]);
                File.Move(LockPath + ".tmp", LockPath, true);
            }
            lastInput = Environment.TickCount64; Render();
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void Security()
    {
        Body.Children.Add(Label("隐私与安全", 19));
        Row("应用锁", "保护启动界面和托盘操作，独立于配置加密", Btn(File.Exists(LockPath) ? "管理" : "设置密码", ConfigureLock));
        if (!File.Exists(LockPath)) return;
        int[] minutes = [0, 1, 5, 15, 30];
        Pick("空闲锁定", "锁定后保持后台连接", ["从不", "1 分钟", "5 分钟", "15 分钟", "30 分钟"], Array.IndexOf(minutes, prefs.IdleMinutes), v => prefs.IdleMinutes = minutes[v]);
        Row("立即锁定", "使用应用密码返回", Btn("锁定应用", Shield));
    }
}
