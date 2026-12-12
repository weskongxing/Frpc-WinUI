using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    IEnumerable<string> Records => prefs.Files.Concat(prefs.Servers);
    string ServerFor(string k) => prefs.Links.TryGetValue(k, out var s) && prefs.Servers.Contains(s) ? s : throw new IOException("请先关联服务器");
    string Compose(string k)
    {
        var server = ServerFor(k);
        if (Cloud(k)) return ReadProfile(server);
        var model = Model(k, ReadProfile(k));
        foreach (var item in Model(server, ReadProfile(server))) model[item.Key] = item.Value?.DeepClone();
        return model.ToJsonString();
    }
    void Persist()
    {
        if (!writable) throw new IOException("配置目录不可写");
        File.WriteAllText(Settings + ".tmp", JsonSerializer.Serialize(prefs));
        File.Move(Settings + ".tmp", Settings, true);
    }
    string CreateRecord(bool server, bool cloud, string name, string raw, string? parent = null)
    {
        var k = Path.Combine("data", server ? "servers" : "configs", Guid.NewGuid().ToString("N"), cloud ? "cloud.token" : "frpc.json");
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath(k))!);
        WriteProfile(k, raw);
        (server ? prefs.Servers : prefs.Files).Add(k);
        prefs.Names[k] = name;
        if (parent != null) prefs.Links[k] = parent;
        return k;
    }
    void Forget(string k)
    {
        prefs.Names.Remove(k); prefs.Auto.Remove(k); prefs.Versions.Remove(k); prefs.Files.Remove(k); prefs.Servers.Remove(k); prefs.Links.Remove(k);
    }
    void Erase(string k)
    {
        var path = ConfigPath(k);
        foreach (var suffix in new[] { "", ".vault", ".bak" }) File.Delete(path + suffix);
        RemoveEmptyProfileFolder(path);
    }
    static void RemoveEmptyProfileFolder(string path)
    {
        var folder = Path.GetDirectoryName(path)!;
        if (Guid.TryParseExact(Path.GetFileName(folder), "N", out _) && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }
    void Split(string file, string raw, bool migrate)
    {
        var snapshot = JsonSerializer.Serialize(prefs);
        var cloud = Cloud(file);
        var name = migrate ? NameOf(file) : Path.GetFileNameWithoutExtension(file);
        var model = cloud ? new JsonObject() : Model(file, raw);
        var host = cloud ? name : model["serverAddr"]?.ToString() ?? "127.0.0.1";
        var config = new JsonObject();
        foreach (var field in new[] { "serverAddr", "serverPort", "auth", "user", "transport", "loginFailExit", "dnsServer", "metadatas" })
        {
            if (model.Remove(field, out var node)) config[field] = node;
        }
        var created = new List<string>();
        try
        {
            var server = prefs.Servers.FirstOrDefault(x => Cloud(x) == cloud && (cloud ? ReadProfile(x) == raw : JsonNode.DeepEquals(config, Model(x, ReadProfile(x)))));
            if (server == null)
            {
                var title = host;
                for (int i = 2; prefs.Servers.Any(s => NameOf(s) == title); i++) title = host + " (" + i + ")";
                server = CreateRecord(true, cloud, title, cloud ? raw : config.ToJsonString()); created.Add(server);
            }
            var groups = new List<(string title, JsonObject data)>();
            if (!migrate && model["proxies"] is JsonArray proxies && proxies.Count > 1 && !model.ContainsKey("visitors") && !model.ContainsKey("includes") && !model.ContainsKey("webServer"))
            {
                model.Remove("proxies");
                foreach (var entry in proxies)
                {
                    var part = model.DeepClone().AsObject();
                    part["proxies"] = new JsonArray(entry?.DeepClone());
                    groups.Add((entry?["name"]?.ToString() ?? name, part));
                }
            }
            else if (migrate || model.ContainsKey("proxies") || model.ContainsKey("visitors") || model.ContainsKey("includes") || model.Count > 0) groups.Add((name, model));
            foreach (var group in groups)
            {
                var k = CreateRecord(false, cloud, group.title, group.data.ToJsonString(), server); created.Add(k);
                if (migrate)
                {
                    if (prefs.Auto.Contains(file)) prefs.Auto.Add(k);
                    if (prefs.Versions.TryGetValue(file, out var version)) prefs.Versions[k] = version;
                    var index = prefs.Files.IndexOf(file); prefs.Files.Remove(k); prefs.Files.Insert(index, k); Forget(file);
                }
            }
            Persist();
        }
        catch
        {
            prefs = JsonSerializer.Deserialize<Options>(snapshot)!;
            foreach (var k in created) Erase(k);
            throw;
        }
        if (migrate) Erase(file);
    }
    void Migrate()
    {
        if (Protected && master == null) return;
        foreach (var f in prefs.Files.Where(k => !prefs.Links.ContainsKey(k)).ToArray())
        {
            try { Split(f, ReadProfile(f), true); } catch (Exception ex) { Warn(ex.Message); }
        }
        foreach (var server in prefs.Servers)
        {
            var members = prefs.Files.Where(k => prefs.Links.GetValueOrDefault(k) == server).ToList();
            var versions = members.Where(prefs.Versions.ContainsKey).Select(k => prefs.Versions[k]).Distinct().ToList();
            if (versions.Count == 0) continue;
            prefs.Versions.TryAdd(server, versions[0]);
            if (versions.Count > 1) Warn(NameOf(server) + " 原有多个内核版本，已采用 " + prefs.Versions[server]);
            foreach (var k in members) prefs.Versions.Remove(k);
        }
    }
    readonly HashSet<string> removing = new();
    async void RemoveRecord(string k)
    {
        bool server = prefs.Servers.Contains(k);
        var affected = server ? prefs.Files.Where(f => prefs.Links.GetValueOrDefault(f) == k).ToArray() : new[] { k };
        if (removing.Count != 0) return;
        removing.Add(k);
        removing.UnionWith(affected);
        try
        {
            bool running = affected.Any(IsRunning);
            var prompt = !running ? "将永久删除本地配置文件" : server
                ? "当前服务器正被一个或多个隧道使用，是否强制删除，这将永久删除本地配置文件"
                : "当前隧道正在使用中，是否强制删除，这将永久删除本地配置文件";
            if (await Dialog("删除配置", Label(L(prompt) + " · " + NameOf(k)), running ? "强制删除" : "删除").ShowAsync() != ContentDialogResult.Primary) return;
            bool keep = false;
            if (server && affected.Length > 0)
            {
                var choice = Dialog("如何处理关联隧道？", Label($"共 {affected.Length} 条关联隧道。保留将停止隧道并清空服务器选择，一并删除将永久删除这些隧道的本地配置文件。"), "保留");
                choice.SecondaryButtonText = L("一并删除");
                var result = await choice.ShowAsync();
                if (result == ContentDialogResult.None) return;
                keep = result == ContentDialogResult.Primary;
            }
            if (locked || !writable) throw new IOException("当前无法修改配置");
            var snapshot = JsonSerializer.Serialize(prefs);
            // Missing keys identify legacy profiles. Empty values mean deliberately detached.
            if (keep) foreach (var id in affected) { prefs.Links[id] = ""; prefs.Auto.Remove(id); }
            var deleted = server && !keep ? affected.Append(k).ToArray() : new[] { k };
            foreach (var id in deleted) Forget(id);
            try { Persist(); } catch { prefs = JsonSerializer.Deserialize<Options>(snapshot)!; throw; }
            SyncGroups();
            var errors = new List<string>();
            foreach (var id in deleted)
            {
                try { Erase(id); } catch (Exception ex) { errors.Add(ex.Message); }
            }
            Render();
            if (errors.Count > 0) Warn(string.Join(Environment.NewLine, errors));
        }
        catch (Exception ex) { Warn(ex.Message); Render(); }
        finally { removing.Clear(); }
    }
    void Servers()
    {
        if (prefs.Servers.Count == 0) { GettingStarted(true); return; }
        Tools.Children.Add(Btn("新建 frp 服务器", () => ServerForm(false), true));
        Tools.Children.Add(Btn("Cloudflare Tunnel", () => ServerForm(true)));
        foreach (var id in prefs.Servers)
        {
            var info = Cloud(id) ? null : Model(id, ReadProfile(id));
            string address = info == null ? "Cloudflare Tunnel" : (info["serverAddr"]?.ToString() ?? "127.0.0.1") + ":" + (info["serverPort"]?.ToString() ?? "7000");
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            actions.Children.Add(Btn("内核 · " + prefs.Versions.GetValueOrDefault(id, "默认"), () => Choose(id)));
            actions.Children.Add(Btn("编辑", () => ServerForm(Cloud(id), id)));
            actions.Children.Add(Btn("复制", () =>
            {
                try { var data = new Windows.ApplicationModel.DataTransfer.DataPackage(); data.SetText(Cloud(id) ? NameOf(id) : address); Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data); } catch (Exception ex) { Warn(ex.Message); }
            }));
            actions.Children.Add(Btn("删除", () => RemoveRecord(id)));
            Row(NameOf(id), address + "   ·   " + prefs.Links.Values.Count(x => x == id) + " 条隧道", actions);
        }
    }
    async void ServerForm(bool cloud, string? id = null)
    {
        try
        {
            var panel = new StackPanel { Spacing = 10, MinWidth = 340 };
            var config = id == null || cloud ? new JsonObject() : Model(id, ReadProfile(id));
            var name = Field(panel, "服务器名称", id == null ? "" : NameOf(id));
            var host = cloud ? null : Field(panel, "服务器地址", config["serverAddr"]?.ToString() ?? "");
            var port = cloud ? null : Field(panel, "服务器端口", config["serverPort"]?.ToString() ?? "7000");
            var token = new PasswordBox { Header = cloud ? "Tunnel Token" : "认证 Token（可选）", Password = cloud ? (id == null ? "" : ReadProfile(id)) : config["auth"]?["token"]?.ToString() ?? "" };
            panel.Children.Add(token);
            var err = Label(""); panel.Children.Add(err);
            var dialog = Dialog(cloud ? "Cloudflare Tunnel" : "frp 服务器", panel);
            dialog.PrimaryButtonClick += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(name.Text) || prefs.Servers.Any(x => x != id && NameOf(x) == name.Text.Trim())) err.Text = "请填写唯一的服务器名称";
                else if (cloud && string.IsNullOrWhiteSpace(token.Password)) err.Text = "请输入 Token";
                else if (!cloud && (string.IsNullOrWhiteSpace(host!.Text) || !ushort.TryParse(port!.Text, out var n) || n == 0)) err.Text = "请检查地址和端口";
                else return;
                e.Cancel = true;
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            if (!cloud)
            {
                config["serverAddr"] = host!.Text.Trim(); config["serverPort"] = int.Parse(port!.Text);
                if (token.Password.Length > 0 || config["auth"]?["token"] != null) { config["auth"] ??= new JsonObject(); config["auth"]!["token"] = token.Password; }
            }
            var raw = cloud ? token.Password.Trim() : config.ToJsonString();
            if (id == null) CreateRecord(true, cloud, name.Text.Trim(), raw);
            else { WriteProfile(id, raw); prefs.Names[id] = name.Text.Trim(); }
            Persist(); Render();
            if (id != null) SyncGroups();
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void Selector(StackPanel panel, string title, ComboBox combo)
    {
        var grid = new Grid(); grid.Children.Add(Label(title));
        combo.HorizontalAlignment = HorizontalAlignment.Right; combo.MinWidth = 155; combo.MaxWidth = 235;
        grid.Children.Add(combo); panel.Children.Add(grid);
    }
}
