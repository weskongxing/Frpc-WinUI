using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tomlyn;
using YamlDotNet.Serialization;
using Windows.ApplicationModel.DataTransfer;
namespace FrpcWinUI;

public sealed partial class MainPage
{

    async Task SaveModel(string key, JsonObject model, string before)
    {
        var value = model.ToJsonString(new() { WriteIndented = true });
        if (!key.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            value = key.EndsWith(".toml", StringComparison.OrdinalIgnoreCase) ? Toml.FromModel(ToToml(model)) :
                new SerializerBuilder().WithQuotingNecessaryStrings().Build().Serialize(new DeserializerBuilder().WithAttemptingUnquotedStringTypeDeserialization().Build().Deserialize<object>(value));
            if (!JsonNode.DeepEquals(model, Model(key, value))) throw new InvalidDataException("转换可能改变字段类型，已取消。");
            if (await Dialog("确认重排配置", new TextBox { Header = "表单保存会重排格式并移除注释，请核对内容。", IsReadOnly = true, AcceptsReturn = true, Height = 300, Text = value }).ShowAsync() != ContentDialogResult.Primary) return;
        }
        if (before != ReadProfile(key)) throw new IOException("配置已被其他程序修改，请重新打开。");
        WriteProfile(key, value); Render();
        if (active.ContainsKey(key)) Warn("重启隧道后生效。");
    }
    async void Append(string k, bool visitor)
    {
        try
        {
            var original = ReadProfile(k); var model = Model(k, original); var group = visitor ? "visitors" : "proxies";
            var p = new StackPanel { Spacing = 8 };
            var name = Field(p, "代理名称", visitor ? "visitor" : "service");
            var kind = new ComboBox { ItemsSource = visitor ? new[] { "stcp", "sudp", "xtcp" } : new[] { "tcp", "udp" }, SelectedIndex = 0 }; p.Children.Add(kind);
            var ip = Field(p, "本地地址", "127.0.0.1");
            var port = Field(p, "本地端口", "");
            var target = Field(p, visitor ? "服务端代理名称" : "远程端口", "");
            var secret = new PasswordBox { Header = L("访问密钥") };
            var count = new NumberBox { Header = L("连续端口数量"), Minimum = 1, Maximum = 256, Value = 1, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
            if (visitor) p.Children.Add(secret); else p.Children.Add(count);
            if (await Dialog(visitor ? "新建 Visitor" : "批量端口", new ScrollViewer { Content = p, MaxHeight = 450 }).ShowAsync() != ContentDialogResult.Primary) return;
            int size = (int)count.Value;
            int start = int.Parse(port.Text); int other = visitor ? 1 : int.Parse(target.Text);
            if (size < 1 || size > 256 || start < 1 || start > 65536 - size || other < 1 || other > 65536 - size || string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(target.Text)) throw new Exception("名称或端口范围无效");
            model[group] ??= new JsonArray();
            var list = model[group]!.AsArray();
            for (int i = 0; i < size; i++)
            {
                var alias = name.Text.Trim() + (size == 1 ? "" : "-" + (i + 1));
                if (list.Any(x => x?["name"]?.ToString() == alias)) throw new Exception("名称重复 " + alias);
                var item = new JsonObject { ["name"] = alias, ["type"] = kind.SelectedItem.ToString() };
                if (visitor) { item["bindAddr"] = ip.Text; item["bindPort"] = start; item["serverName"] = target.Text; item["secretKey"] = secret.Password; }
                else { item["localIP"] = ip.Text; item["localPort"] = start + i; item["remotePort"] = other + i; }
                list.Add(item);
            }
            await SaveModel(k, model, original);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
}
