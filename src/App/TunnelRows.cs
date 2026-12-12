using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FrpcWinUI;

public sealed partial class MainPage
{
    string filterText = "", batch = "", sort = "默认顺序";
    readonly HashSet<string> selected = new();

    void ResetSelection()
    {
        selected.Clear();
        batch = "";
    }

    Button OptionsButton(string text, string[] choices, Action<string> choose)
    {
        var menu = new MenuFlyout
        {
            Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft
        };
        foreach (var choice in choices)
        {
            var item = new MenuFlyoutItem { Text = L(choice) };
            item.Click += (_, _) => choose(choice);
            menu.Items.Add(item);
        }
        var content = new Grid { ColumnSpacing = 10 };
        content.ColumnDefinitions.Add(new());
        content.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        content.Children.Add(Label(text));
        var arrow = new AnimatedIcon
        {
            Source = new Microsoft.UI.Xaml.Controls.AnimatedVisuals.AnimatedChevronDownSmallVisualSource(),
            FallbackIconSource = new FontIconSource { Glyph = "\uE70D", FontSize = 12 },
            Width = 12, Height = 12, Opacity = .8
        };
        AnimatedIcon.SetState(arrow, "Normal");
        Grid.SetColumn(arrow, 1);
        content.Children.Add(arrow);
        var button = new Button
        {
            Content = content, Flyout = menu, Width = 108, Height = 32,
            Padding = new Thickness(12, 0, 14, 0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, L(text));
        return button;
    }

    string ServerLabel(string key) => prefs.Links.TryGetValue(key, out var id) && prefs.Servers.Contains(id)
        ? NameOf(id) : L("未选择服务器");

    static string Endpoint(string host, string port) =>
        host.Contains(':') ? $"[{host.Trim('[', ']')}]:{port}" : $"{host}:{port}";

    string TunnelDescription(string key, Dictionary<string, string> hosts)
    {
        var server = prefs.Links.GetValueOrDefault(key, "");
        var version = prefs.Versions.GetValueOrDefault(server, "默认");
        var header = $"{ServerLabel(key)}   ·   {Engine(key)}   ·   {version}";
        if (Cloud(key)) return header;

        try
        {
            if (server.Length > 0 && !hosts.ContainsKey(server) && prefs.Servers.Contains(server))
                hosts[server] = Model(server, ReadProfile(server))["serverAddr"]?.ToString() ?? "127.0.0.1";

            var config = Model(key, ReadProfile(key));
            if (config["proxies"] is not JsonArray rules || rules.Count == 0) return header;
            var lines = new List<string> { header };
            foreach (var rule in rules.OfType<JsonObject>())
            {
                var protocol = rule["type"]?.ToString().ToUpperInvariant() ?? "TCP";
                var parts = new List<string> { protocol };
                if (rules.Count > 1 && rule["name"] is JsonValue name) parts.Add(name.ToString());

                var local = rule["plugin"]?["localAddr"]?.ToString();
                if (local == null && rule["localPort"] is JsonValue port)
                    local = Endpoint(rule["localIP"]?.ToString() ?? "127.0.0.1", port.ToString());
                if (local != null) parts.Add(L("本地地址") + "  " + local);

                if (protocol is "TCP" or "UDP")
                {
                    var remote = rule["remotePort"]?.ToString() ?? "0";
                    if (remote == "0") parts.Add(L("远程端口") + "  " + L("动态分配"));
                    else if (hosts.TryGetValue(server, out var host))
                        parts.Add(L("映射地址") + "  " + Endpoint(host, remote));
                    else parts.Add(L("远程端口") + "  " + remote);
                }
                if (rule["customDomains"] is JsonArray domains && domains.Count > 0)
                    parts.Add(L("映射地址") + "  " + string.Join(", ", domains));
                if (rule["subdomain"] is JsonValue subdomain) parts.Add(L("子域名") + "  " + subdomain);
                if (rule["locations"] is JsonArray paths && paths.Count > 0)
                    parts.Add("URL  " + string.Join(", ", paths));
                lines.Add(string.Join("   ·   ", parts));
            }
            return string.Join(Environment.NewLine, lines);
        }
        catch (Exception)
        {
            return header + "   ·   " + L("无法读取配置");
        }
    }

    void TunnelRows()
    {
        var hosts = new Dictionary<string, string>();
        var descriptions = prefs.Files.ToDictionary(key => key, key => TunnelDescription(key, hosts));
        var list = new StackPanel { Spacing = 10 };
        var apply = Btn(batch, () => ApplyBatch(batch, selected.ToArray()), true);
        void Count()
        {
            apply.IsEnabled = selected.Count > 0;
            apply.Content = $"{L(batch)} ({selected.Count})";
        }
        void Populate()
        {
            list.Children.Clear();
            states.Clear();
            IEnumerable<string> files = prefs.Files;
            files = files.Where(k => $"{NameOf(k)} {descriptions[k]}".Contains(filterText, StringComparison.OrdinalIgnoreCase));
            files = sort switch
            {
                "名称升序" => files.OrderBy(NameOf),
                "名称降序" => files.OrderByDescending(NameOf),
                "按服务器" => files.OrderBy(ServerLabel).ThenBy(NameOf),
                "已启用优先" => files.OrderByDescending(Enabled),
                _ => files
            };
            foreach (var key in files)
            {
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                actions.Children.Add(states[key] = Label(""));
                if (batch == "")
                {
                    Actions(key, actions);
                    var toggle = Btn(Enabled(key) ? "禁用" : "启用", () => ApplyBatch(Enabled(key) ? "禁用" : "启用", [key]));
                    toggle.IsEnabled = prefs.Servers.Contains(prefs.Links.GetValueOrDefault(key, ""));
                    actions.Children.Add(toggle);
                }
                var row = MakeRow(NameOf(key), descriptions[key], actions);
                if (batch != "")
                {
                    var box = new CheckBox { IsChecked = selected.Contains(key), MinWidth = 32, VerticalAlignment = VerticalAlignment.Center };
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, NameOf(key));
                    box.Click += (_, _) =>
                    {
                        if (box.IsChecked == true) selected.Add(key); else selected.Remove(key);
                        Count();
                    };
                    row.ColumnDefinitions.Insert(0, new ColumnDefinition { Width = GridLength.Auto });
                    foreach (FrameworkElement child in row.Children) Grid.SetColumn(child, Grid.GetColumn(child) + 1);
                    row.Children.Add(box);
                }
                list.Children.Add(row);
            }
            Refresh();
        }
        var bar = new Grid { ColumnSpacing = 8 };
        bar.ColumnDefinitions.Add(new());
        bar.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var query = new TextBox { PlaceholderText = L("搜索隧道或服务器"), Text = filterText };
        query.TextChanged += (_, _) => { filterText = query.Text; Populate(); };
        bar.Children.Add(query);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        tools.Children.Add(OptionsButton("排序", ["默认顺序", "名称升序", "名称降序", "按服务器", "已启用优先"], choice => { sort = choice; Populate(); }));
        if (batch == "")
            tools.Children.Add(OptionsButton("批量编辑", ["启用", "禁用", "删除"], choice => { batch = choice; Render(); }));
        else
        {
            Count();
            tools.Children.Add(apply);
            tools.Children.Add(Btn("取消", () => { ResetSelection(); Render(); }));
        }
        Grid.SetColumn(tools, 1);
        bar.Children.Add(tools);
        Body.Children.Add(bar);
        Body.Children.Add(list);
        Populate();
    }

    async void ApplyBatch(string operation, string[] keys)
    {
        try
        {
            if (keys.Length == 0 || locked) return;
            bool delete = operation == "删除";
            if (delete)
            {
                var names = string.Join(Environment.NewLine, keys.Select(NameOf));
                var details = new ScrollViewer { MaxHeight = 320, Content = Label($"将停止并永久删除以下 {keys.Length} 条隧道的本地配置文件。\n\n{names}") };
                if (await Dialog("批量删除", details, "删除").ShowAsync() != ContentDialogResult.Primary || locked) return;
            }
            var snapshot = JsonSerializer.Serialize(prefs);
            foreach (var k in keys)
            {
                if (delete) Forget(k);
                else if (operation == "禁用") prefs.Auto.Remove(k);
                else if (prefs.Servers.Contains(prefs.Links.GetValueOrDefault(k, ""))) prefs.Auto.Add(k);
                else Warn("已跳过未选择服务器的隧道");
            }
            try { Persist(); }
            catch { prefs = JsonSerializer.Deserialize<Options>(snapshot)!; throw; }
            ResetSelection();
            SyncGroups();
            if (delete)
            {
                foreach (var k in keys)
                    try { Erase(k); } catch (Exception ex) { Warn(ex.Message); }
            }
            Render();
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
}
