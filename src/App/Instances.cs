using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    readonly HashSet<string> restart = new();
    readonly Dictionary<string, Button> buttons = new();
    string NameOf(string key) => prefs.Names.GetValueOrDefault(key, Path.GetFileNameWithoutExtension(key));
    async void ManageName(string key, bool duplicate)
    {
        try
        {
            var box = new TextBox { Header = L("隧道名称"), Text = NameOf(key) + (duplicate ? " (2)" : "") };
            if (await Dialog(duplicate ? "复制隧道" : "重命名", box).ShowAsync() != ContentDialogResult.Primary) return;
            if (string.IsNullOrWhiteSpace(box.Text)) throw new InvalidDataException("名称不能为空");
            if (duplicate)
            {
                var dst = Path.Combine("data", "configs", Guid.NewGuid().ToString("N"), Path.GetFileName(key));
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath(dst))!);
                WriteProfile(dst, ReadProfile(key));
                prefs.Versions[dst] = prefs.Versions.GetValueOrDefault(key, "默认");
                prefs.Links[dst] = ServerFor(key); prefs.Files.Add(dst); key = dst;
            }
            prefs.Names[key] = box.Text.Trim(); Save(); Render();
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void More(string key, Action<string, Action> add)
    {
        add("重命名", () => ManageName(key, false));
        add("复制隧道", () => ManageName(key, true));
        add("重启", () =>
        {
            if (active.TryGetValue(key, out var proc)) { restart.Add(key); Stop(proc); }
            else Start(key);
        });
        add("查看日志", () =>
        {
            instance = NameOf(key); search = level = ""; live = true;
            Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(x => x.Tag as string == "日志");
        });
        add("上移", () => MoveProfile(key, -1));
        add("下移", () => MoveProfile(key, 1));
    }
    void MoveProfile(string key, int step)
    {
        int index = prefs.Files.IndexOf(key), next = index + step;
        if (index < 0 || next < 0 || next >= prefs.Files.Count) return;
        prefs.Files.RemoveAt(index); prefs.Files.Insert(next, key); Save(); Render();
    }
}
