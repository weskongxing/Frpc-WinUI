using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;
namespace FrpcWinUI;

public sealed partial class MainPage
{

    readonly Dictionary<string, Button> buttons = new();
    string NameOf(string key) => prefs.Names.GetValueOrDefault(key, Path.GetFileNameWithoutExtension(key));
    void More(string key, Action<string, Action> add)
    {
        add("复制隧道", () => Form(key, Cloud(key), true));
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
