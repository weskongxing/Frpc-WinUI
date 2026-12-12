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
    async void Form(string? k, bool cloud = false, bool duplicate = false)
    {
        try
        {
            var p = new StackPanel { Spacing = 9, MinWidth = 340 };
            var name = Field(p, "隧道名称", k == null ? "" : NameOf(k) + (duplicate ? " (2)" : ""));

            var servers = prefs.Servers.Where(x => Cloud(x) == cloud).ToList();
            if (servers.Count == 0) { Warn("请先在代理页新建对应的服务器"); return; }
            var choice = new ComboBox { ItemsSource = servers.Select(NameOf).ToArray(), SelectedIndex = k == null ? 0 : servers.IndexOf(prefs.Links.GetValueOrDefault(k, "")) };
            Selector(p, "服务器选择", choice);
            var original = k == null ? "" : ReadProfile(k);
            var model = k == null || cloud ? new JsonObject() : Model(k, original);
            var editors = new List<Func<string, JsonObject>>();
            if (!cloud)
            {
                var list = model["proxies"]?.AsArray();
                if (list == null && k == null) editors.Add(ProxyFields(p, new JsonObject()));
                if (list != null)
                {
                    foreach (var node in list)
                    {
                        var proxy = node!.AsObject();
                        if (list.Count > 1) p.Children.Add(Label(proxy["name"]?.ToString() ?? "FRP", 18));
                        editors.Add(ProxyFields(p, proxy));
                    }
                }
            }
            var error = Label("");
            p.Children.Add(error);
            var scroll = new ScrollViewer { Content = p, MaxHeight = 480 };
            var dialog = Dialog(duplicate ? "复制隧道" : k == null ? (cloud ? "Cloudflare Tunnel" : "新建 frp 隧道") : "编辑", scroll);
            var value = "{}";
            dialog.PrimaryButtonClick += (_, e) =>
            {
                try
                {
                    var title = name.Text.Trim();
                    if (title.Length == 0 || choice.SelectedIndex < 0) throw new Exception("请填写隧道名称并选择服务器");
                    if (editors.Count > 0)
                    {
                        var result = new JsonArray();
                        for (int i = 0; i < editors.Count; i++)
                        {
                            var ruleName = editors.Count == 1 ? title : duplicate ? $"{title}-{i + 1}" : model["proxies"]![i]!["name"]!.ToString();
                            result.Add(editors[i](ruleName));
                        }
                        model["proxies"] = result;
                    }
                    value = model.ToJsonString(new() { WriteIndented = true });
                }
                catch (Exception ex) { e.Cancel = true; error.Text = ex.Message; error.StartBringIntoView(); }
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            var selected = servers[choice.SelectedIndex];
            if (k == null || duplicate)
            {
                var created = CreateRecord(false, cloud, name.Text.Trim(), value, selected);
                if (k != null) prefs.Versions[created] = prefs.Versions.GetValueOrDefault(k, "默认");
                try { Persist(); } catch { Forget(created); Erase(created); throw; }
                Render(); Start(created);
            }
            else
            {
                if (ReadProfile(k) != original) throw new IOException("配置已变更");
                var previousName = NameOf(k);
                var previousServer = prefs.Links.GetValueOrDefault(k, "");
                WriteProfile(k, value);
                prefs.Names[k] = name.Text.Trim(); prefs.Links[k] = selected;
                try { Persist(); }
                catch
                {
                    prefs.Names[k] = previousName; prefs.Links[k] = previousServer; WriteProfile(k, original); throw;
                }
                Render();
                RestartIfRunning(k);
            }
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
        Add("编辑", () => Form(k, Cloud(k)));
        if (!Cloud(k)) { Add("校验配置", () => Verify(k)); Add("导出 TOML", () => Export(k)); }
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
