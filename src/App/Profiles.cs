using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Diagnostics;
using Windows.Storage.Pickers;
using WinRT.Interop;
using Tomlyn;
using YamlDotNet.Serialization;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    static bool Cloud(string k) => k.EndsWith(".token", StringComparison.OrdinalIgnoreCase);
    static string Engine(string k) => Cloud(k) ? "cloudflared" : "frpc";
    static string ConfigPath(string k)
    {
        var path = Path.GetFullPath(k, Root);
        if (!path.StartsWith(Data + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("配置路径超出 data");
        return path;
    }
    static string Core(string engine, string version)
    {
        if (version == "默认") return Path.Combine(Root, engine + ".exe");
        if (!System.Text.RegularExpressions.Regex.IsMatch(version, @"\A[vV]?\d+(\.\d+){1,3}\z")) throw new IOException("版本号无效");
        return Path.Combine(Root, "cores", engine, version, engine + ".exe");
    }
    string Binary(string k) => Core(Engine(k), prefs.Versions.GetValueOrDefault(k, "默认"));
    ContentDialog Dialog(string title, UIElement content, string action = "保存") => new()
    {
        XamlRoot = XamlRoot,
        Title = L(title),
        Content = content,
        PrimaryButtonText = L(action),
        CloseButtonText = L("取消"),
        RequestedTheme = ((FrameworkElement)MainWindow.Current.Content).RequestedTheme
    };
    static TextBox Field(StackPanel p, string header, string value)
    {
        var t = new TextBox { Header = L(header), Text = value }; p.Children.Add(t); return t;
    }
    async void Form(string? k, bool cloud = false, string draftHost = "127.0.0.1", string draftPort = "")
    {
        try
        {
            var p = new StackPanel { Spacing = 9, MinWidth = 340 };
            var name = Field(p, "隧道名称", k == null ? "" : NameOf(k));

            var servers = prefs.Servers.Where(x => Cloud(x) == cloud).ToList();
            if (servers.Count == 0) { Warn("请先在代理页新建对应的服务器"); return; }
            var choice = new ComboBox { ItemsSource = servers.Select(NameOf).ToArray(), SelectedIndex = k == null ? 0 : servers.IndexOf(ServerFor(k)) };
            Selector(p, "服务器选择", choice);
            var original = k == null ? "" : ReadProfile(k);
            var model = k == null || cloud ? new JsonObject() : Model(k, original);
            var proxies = model["proxies"]?.AsArray();
            var index = await SelectProxy(proxies);
            if (index == null) return;
            var proxy = proxies != null && index < proxies.Count ? proxies[index.Value] : null;
            string[] protocols = ["tcp", "udp", "http", "https", "stcp", "sudp", "xtcp", "tcpmux"];
            var current = proxy?["type"]?.ToString() ?? "tcp";
            var type = new ComboBox { ItemsSource = protocols, SelectedIndex = Array.IndexOf(protocols, current), IsEnabled = proxy == null };
            Selector(p, "代理协议", type);
            var alias = Field(p, "代理名称", proxy?["name"]?.ToString() ?? "");
            if (proxy == null) alias.PlaceholderText = "默认使用隧道名称";
            var host = Field(p, "本地地址", proxy?["localIP"]?.ToString() ?? draftHost);
            var local = Field(p, "本地端口", proxy?["localPort"]?.ToString() ?? draftPort);
            var remote = Field(p, "远程端口", proxy?["remotePort"]?.ToString() ?? "");
            var domains = Field(p, "自定义域名（逗号分隔）", string.Join(",", proxy?["customDomains"]?.AsArray().Select(x => x!.ToString()) ?? []));
            var secret = new PasswordBox { Header = L("访问密钥"), Password = proxy?["secretKey"]?.ToString() ?? "" }; p.Children.Add(secret);
            void Fields()
            {
                var protocol = type.SelectedItem as string;
                remote.Visibility = protocol is "tcp" or "udp" ? Visibility.Visible : Visibility.Collapsed;
                domains.Visibility = protocol is "http" or "https" or "tcpmux" ? Visibility.Visible : Visibility.Collapsed;
                secret.Visibility = protocol is "stcp" or "sudp" or "xtcp" ? Visibility.Visible : Visibility.Collapsed;
            }
            Fields(); type.SelectionChanged += (_, _) => Fields();
            if (cloud) { while (p.Children.Count > 2) p.Children.RemoveAt(2); }
            if (!protocols.Contains(current) || proxy?["plugin"] != null) throw new Exception("该协议或插件暂不支持表单编辑。");
            var err = Label(""); p.Children.Add(err);
            var d = Dialog(cloud ? "Cloudflare Tunnel" : "frpc 连接", new ScrollViewer { Content = p, MaxHeight = 475 });
            string value = "";
            d.PrimaryButtonClick += (_, e) =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(name.Text) || name.Text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new Exception("请填写有效名称");
                    if (cloud) { value = "{}"; return; }
                    static int Port(TextBox t) => int.TryParse(t.Text, out var n) && n is > 0 and <= 65535 ? n : throw new Exception(t.Header + " 应为 1–65535");
                    if (string.IsNullOrWhiteSpace(alias.Text)) alias.Text = name.Text.Trim();
                    if (new[] { alias, host }.Any(x => string.IsNullOrWhiteSpace(x.Text))) throw new Exception("请填写地址和代理名称");
                    model["proxies"] ??= new JsonArray();
                    if (proxy == null) { proxy = new JsonObject(); model["proxies"]!.AsArray().Add(proxy); }
                    proxy["type"] = type.SelectedItem.ToString(); proxy["name"] = alias.Text;
                    proxy["localIP"] = host.Text; proxy["localPort"] = Port(local); if (remote.Visibility == Visibility.Visible) proxy["remotePort"] = Port(remote);
                    if (domains.Visibility == Visibility.Visible)
                    {
                        if (domains.Text.Length == 0 && proxy["subdomain"] == null) throw new Exception("请输入域名");
                        if (domains.Text.Length > 0) proxy["customDomains"] = JsonSerializer.SerializeToNode(domains.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
                        if (type.SelectedItem as string == "tcpmux") proxy["multiplexer"] = "httpconnect";
                    }
                    if (secret.Visibility == Visibility.Visible) proxy["secretKey"] = secret.Password;
                    value = model.ToJsonString(new() { WriteIndented = true });
                }
                catch (Exception ex) { e.Cancel = true; err.Text = ex.Message; }
            };
            if (await d.ShowAsync() != ContentDialogResult.Primary) return;
            var selected = servers[choice.SelectedIndex];
            if (k == null) CreateRecord(false, cloud, name.Text.Trim(), value, selected);
            else
            {
                if (ReadProfile(k) != original) throw new IOException("配置已变更");
                WriteProfile(k, value); prefs.Names[k] = name.Text.Trim(); prefs.Links[k] = selected;
                if (active.ContainsKey(k)) Warn("重启隧道后生效。");
            }
            Persist();
            Render();
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    static void Parse(string key, string value)
    {
        switch (Path.GetExtension(key).ToLowerInvariant())
        {
            case ".json": JsonNode.Parse(value)!.AsObject(); break;
            case ".toml": Toml.ToModel(value); break;
            case ".yaml": case ".yml": new DeserializerBuilder().WithDuplicateKeyChecking().Build().Deserialize<Dictionary<string, object>>(value); break;
            case ".token": break;
            default: throw new InvalidDataException("不支持该文件类型");
        }
    }
    async void Verify(string k)
    {
        try
        {
            using var runtime = Materialize(k);
            var si = new ProcessStartInfo(Binary(k)) { ArgumentList = { "verify", "-c", runtime.Path }, WorkingDirectory = Path.GetDirectoryName(runtime.Path)!, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var process = Process.Start(si)!;
            var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(15000);
            try { await process.WaitForExitAsync(timeout.Token); } catch { process.Kill(true); throw; }
            await Task.WhenAll(stdout, stderr);
            Warn(process.ExitCode == 0 ? "内核校验通过" : "内核校验失败，请检查配置和引用文件。");
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void Actions(string k, StackPanel actions)
    {
        var menu = new MenuFlyout();
        void Add(string label, Action run)
        {
            var item = new MenuFlyoutItem { Text = L(label) }; item.Click += (_, _) => { try { run(); } catch (Exception ex) { Warn(ex.Message); } }; menu.Items.Add(item);
        }
        Add("表单编辑", () => Form(k, Cloud(k)));
        if (!Cloud(k)) { Add("批量端口", () => Append(k, false)); Add("新建 Visitor", () => Append(k, true)); Add("校验配置", () => Verify(k)); Add("导出 TOML", () => Export(k)); }
        More(k, Add);
        Add("选择内核版本", () => Choose(k));
        Add(prefs.Auto.Contains(k) ? "取消自动启动" : "随客户端启动", () => { if (!prefs.Auto.Remove(k)) prefs.Auto.Add(k); Save(); Render(); });
        Add("删除", () => RemoveRecord(k));
        actions.Children.Add(new Button { Content = "•••", Flyout = menu });
    }
    async void Choose(string k)
    {
        try
        {
            var engine = Engine(k); var dir = Path.Combine(Root, "cores", engine);
            Directory.CreateDirectory(dir);
            var versions = new List<string> { "默认" };
            foreach (var folder in Directory.GetDirectories(dir))
            {
                var v = Path.GetFileName(folder);
                if (System.Text.RegularExpressions.Regex.IsMatch(v, @"\A[vV]?\d+(\.\d+){1,3}\z") && File.Exists(Core(engine, v))) versions.Add(v);
            }
            var box = new ComboBox { ItemsSource = versions, SelectedItem = prefs.Versions.GetValueOrDefault(k, "默认") };
            if (await Dialog(engine + " · 下次启动生效", box).ShowAsync() == ContentDialogResult.Primary && box.SelectedItem is string v2) { prefs.Versions[k] = v2; Save(); Render(); }
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
}
