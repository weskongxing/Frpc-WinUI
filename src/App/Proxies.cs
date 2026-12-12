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
    string? selectedProfile;
    async Task SaveModel(string key, JsonObject model, string before)
    {
        var value = model.ToJsonString(new() { WriteIndented = true });
        if (!key.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            value = key.EndsWith(".toml", StringComparison.OrdinalIgnoreCase) ? Toml.FromModel(ToToml(model)) :
                new SerializerBuilder().WithQuotingNecessaryStrings().Build().Serialize(new DeserializerBuilder().WithAttemptingUnquotedStringTypeDeserialization().Build().Deserialize<object>(value));
            if (!JsonNode.DeepEquals(model, Model(key, value))) throw new InvalidDataException("转换可能改变字段类型，已取消。请改用源码编辑。");
            if (await Dialog("确认重排配置", new TextBox { Header = "表单保存会重排格式并移除注释，请核对内容。", IsReadOnly = true, AcceptsReturn = true, Height = 300, Text = value }).ShowAsync() != ContentDialogResult.Primary) return;
        }
        if (before != ReadProfile(key)) throw new IOException("配置已被其他程序修改，请重新打开。");
        WriteProfile(key, value); Render();
        if (active.ContainsKey(key)) Warn("重启实例后生效。");
    }
    void Proxies()
    {
        var keys = prefs.Files.Where(k => !Cloud(k)).ToList();
        if (keys.Count == 0) { Body.Children.Add(Btn("新建 frpc", () => Form(null), true)); return; }
        var k = selectedProfile != null && keys.Contains(selectedProfile) ? selectedProfile : keys[0];
        var choose = new ComboBox { ItemsSource = keys.Select(NameOf).ToArray(), SelectedIndex = keys.IndexOf(k), MinWidth = 150 };
        choose.SelectionChanged += (_, _) => { if (choose.SelectedIndex >= 0) { selectedProfile = keys[choose.SelectedIndex]; DispatcherQueue.TryEnqueue(Render); } };
        Tools.Children.Add(choose);
        Tools.Children.Add(Btn("表单编辑", () => Form(k), true));
        Tools.Children.Add(Btn("源码编辑", () => Edit(k)));
        var original = ReadProfile(k); var model = Model(k, original);
        var filter = new TextBox { PlaceholderText = L("搜索代理") };
        Body.Children.Add(filter);
        var commands = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        commands.Children.Add(Btn("批量端口", () => Append(k, false)));
        commands.Children.Add(Btn("新建 Visitor", () => Append(k, true)));
        Body.Children.Add(commands);
        int page = 0;
        void List()
        {
            while (Body.Children.Count > 2) Body.Children.RemoveAt(2);
            var rows = new List<(JsonArray group, JsonNode entry, string name, string address, string description)>();
            foreach (var kind in new[] { "proxies", "visitors" })
            {
                if (model[kind] is not JsonArray group) continue;
                foreach (var entry in group)
                {
                    if (entry is not JsonObject item) continue;
                    string local = (item["localIP"] ?? item["bindAddr"])?.ToString() ?? "127.0.0.1";
                    string destination = item["customDomains"] is JsonArray domains ? string.Join(", ", domains.Select(x => x?.ToString())) :
                        kind == "visitors" ? local + ":" + item["bindPort"] : item["remotePort"] != null ? (model["serverAddr"]?.ToString() ?? "127.0.0.1") + ":" + item["remotePort"] : item["subdomain"]?.ToString() ?? "";
                    string name = item["name"]?.ToString() ?? "—";
                    string description = kind == "visitors" ? $"Visitor   ·   {item["type"]}   ·   {destination}  →  {item["serverName"]}" : $"{item["type"]}   ·   {local}:{item["localPort"]}  →  {destination}";
                    if ((name + " " + description).Contains(filter.Text, StringComparison.OrdinalIgnoreCase)) rows.Add((group, item, name, destination, description));
                }
            }
            if (rows.Count == 0) Body.Children.Add(Label("没有匹配的代理"));
            foreach (var row in rows.Skip(page * 12).Take(12))
            {
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                if (row.address != "") actions.Children.Add(Btn("复制", () => { try { var data = new DataPackage(); data.SetText(row.address); Clipboard.SetContent(data); } catch (Exception ex) { Warn(ex.Message); } }));
                actions.Children.Add(Btn("移除", async () =>
                {
                    try
                    {
                        if (await Dialog("移除", Label(row.name), "移除").ShowAsync() != ContentDialogResult.Primary) return;
                        var copy = model.DeepClone().AsObject();
                        var group = ReferenceEquals(row.group, model["proxies"]) ? "proxies" : "visitors";
                        copy[group]!.AsArray().RemoveAt(row.group.IndexOf(row.entry));
                        await SaveModel(k, copy, original);
                    }
                    catch (Exception ex) { Warn(ex.Message); }
                }));
                Row(row.name, row.description, actions);
            }
            if (page > 0) Body.Children.Add(Btn("上一页", () => { page--; List(); }));
            if ((page + 1) * 12 < rows.Count) Body.Children.Add(Btn("下一页", () => { page++; List(); }));
        }
        filter.TextChanged += (_, _) => { if (tab == "代理") { page = 0; List(); } }; List();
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
