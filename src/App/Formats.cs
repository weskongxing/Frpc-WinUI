using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml.Controls;
using Tomlyn;
using Tomlyn.Model;
using YamlDotNet.Serialization;
using Windows.Storage.Pickers;
using WinRT.Interop;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    static JsonObject Model(string k, string raw)
    {
        var obj = Path.GetExtension(k).ToLowerInvariant() switch
        {
            ".toml" => JsonSerializer.SerializeToNode(Toml.ToModel(raw)),
            ".yaml" or ".yml" => JsonSerializer.SerializeToNode(new DeserializerBuilder().WithDuplicateKeyChecking().WithAttemptingUnquotedStringTypeDeserialization().Build().Deserialize<Dictionary<string, object>>(raw)),
            _ => JsonNode.Parse(raw)
        };
        return obj?.AsObject() ?? throw new InvalidDataException("配置必须是对象");
    }
    static object ToToml(JsonNode? n)
    {
        if (n is JsonObject o)
        {
            var t = new TomlTable();
            foreach (var pair in o) t[pair.Key] = ToToml(pair.Value);
            return t;
        }
        if (n is JsonArray a)
        {
            if (a.Count > 0 && a.All(x => x is JsonObject))
            {
                var tables = new TomlTableArray();
                foreach (var row in a) tables.Add((TomlTable)ToToml(row));
                return tables;
            }
            var array = new TomlArray();
            foreach (var item in a) array.Add(ToToml(item));
            return array;
        }
        if (n == null) throw new InvalidDataException("TOML 不支持 null");
        return n.GetValueKind() switch
        {
            JsonValueKind.String => n.GetValue<string>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number when long.TryParse(n.ToString(), out var i) => i,
            JsonValueKind.Number => n.GetValue<double>(),
            _ => throw new InvalidDataException("无法转换为 TOML")
        };
    }
    async void Export(string k)
    {
        try
        {
            if (await Dialog("明文导出", Label("导出的 TOML 可能包含密码、Token 和私有地址。请妥善保管。"), "继续").ShowAsync() != ContentDialogResult.Primary) return;
            var raw = ReadProfile(k);
            if (!k.EndsWith(".toml", StringComparison.OrdinalIgnoreCase))
            {
                var model = Model(k, raw);
                raw = Toml.FromModel(ToToml(model));
                if (!JsonNode.DeepEquals(model, Model("export.toml", raw))) throw new InvalidDataException("格式转换可能丢失字段，已取消导出");
            }
            var picker = new FileSavePicker { SuggestedFileName = Path.GetFileNameWithoutExtension(k) };
            picker.FileTypeChoices.Add("TOML", new List<string> { ".toml" });
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(MainWindow.Current));
            var file = await picker.PickSaveFileAsync();
            if (file != null) await File.WriteAllTextAsync(file.Path, raw);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    async Task<int?> SelectProxy(JsonArray? proxies)
    {
        if (proxies == null || proxies.Count == 0) return 0;
        var choices = proxies.Select((x, i) => $"{i + 1}   {x?["name"]}  ·  {x?["type"]}").Append("＋ 添加代理").ToArray();
        var box = new ComboBox { ItemsSource = choices, SelectedIndex = 0, MinWidth = 250 };
        return await Dialog("选择代理", box, "下一步").ShowAsync() == ContentDialogResult.Primary ? box.SelectedIndex : null;
    }
}
