using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    string search = "", instance = "", level = "";
    bool live = true;
    void Filter()
    {
        console.Text = string.Join(Environment.NewLine, logs.Where(line =>
            line.Contains(search, StringComparison.OrdinalIgnoreCase) &&
            line.Contains(instance, StringComparison.OrdinalIgnoreCase) &&
            (level == "" || line.Contains("[" + level[0] + "]", StringComparison.OrdinalIgnoreCase) || line.Contains(level, StringComparison.OrdinalIgnoreCase))));
    }
    void Journal()
    {
        var query = new TextBox { PlaceholderText = L("搜索当前日志"), Text = search };
        query.TextChanged += (_, _) => { search = query.Text; Filter(); };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        void Combo(string title, string[] list, string value, Action<string> set)
        {
            var c = new ComboBox { ItemsSource = new[] { L(title) }.Concat(list).ToArray(), SelectedIndex = Array.IndexOf(list, value) + 1, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 175 };
            c.SelectionChanged += (_, _) => { set(c.SelectedIndex <= 0 ? "" : (string)c.SelectedItem); Filter(); };
            bar.Children.Add(c);
        }
        Combo("全部服务器", prefs.Servers.Select(NameOf).Distinct().ToArray(), instance, s => instance = s);
        Combo("全部级别", ["DEBUG", "INFO", "WARN", "ERROR"], level, s => level = s);
        var toggle = CompactSwitch(live);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, L("实时"));
        var caption = Label(live ? "实时" : "暂停");
        toggle.Toggled += (_, _) =>
        {
            live = toggle.IsOn;
            caption.Text = L(live ? "实时" : "暂停");
            if (live) Filter();
        };
        bar.Children.Add(caption);
        bar.Children.Add(toggle);
        Tools.Children.Add(Btn("刷新", Filter));
        Tools.Children.Add(Btn("复制", () =>
        {
            try { var data = new DataPackage(); data.SetText(console.Text); Clipboard.SetContent(data); } catch (Exception e) { Warn(e.Message); }
        }));
        Tools.Children.Add(Btn("清空", () => { logs.Clear(); Filter(); }));
        LogFilters.Children.Add(query);
        LogFilters.Children.Add(bar);
        console.IsTextSelectionEnabled = true; console.FontFamily = new FontFamily("Consolas");
        Body.Children.Add(console); Filter();
    }
}
