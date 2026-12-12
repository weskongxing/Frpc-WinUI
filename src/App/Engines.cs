using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.UI.Xaml.Controls;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    void EngineNotice(string message)
    {
        if (tab == "内核") Warn(message);
    }

    static readonly HttpClient http = new() { Timeout = TimeSpan.FromMinutes(4), DefaultRequestHeaders = { { "User-Agent", "Frpc-WinUI/1.1.0" } } };
    readonly HashSet<string> downloading = new();
    static string Digest(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    Button FetchButton(string engine)
    {
        var button = Btn("获取版本", () => { }, true);
        button.Click += (_, _) => Install(engine, button);
        if (downloading.Contains(engine)) { button.IsEnabled = false; button.Content = "获取中"; }
        return button;
    }
    async void ImportEngine()
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(MainWindow.Current));
            picker.FileTypeFilter.Add(".zip");
            var file = await picker.PickSingleFileAsync(); if (file == null) return;
            using var archive = ZipFile.OpenRead(file.Path);
            var entries = archive.Entries.Where(x => x.Name.Equals("frpc.exe", StringComparison.OrdinalIgnoreCase) || x.Name.Equals("cloudflared.exe", StringComparison.OrdinalIgnoreCase) || x.Name.Equals("cloudflared-windows-amd64.exe", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (entries.Length == 0) throw new Exception("压缩包中没有找到 Windows 内核");
            foreach (var entry in entries)
            {
                var engine = entry.Name.StartsWith("frpc", StringComparison.OrdinalIgnoreCase) ? "frpc" : "cloudflared";
                if (entry.Length is < 1024 or > 250000000) throw new InvalidDataException("内核大小异常");
                var version = System.Text.RegularExpressions.Regex.Match(entry.FullName + " " + file.Name, @"\d+\.\d+\.\d+(?:\.\d+)?").Value;
                var input = new TextBox { Header = entry.FullName, Text = version };
                if (await Dialog("导入 " + engine, input, "导入").ShowAsync() != ContentDialogResult.Primary) continue;
                if (!Version.TryParse(input.Text.TrimStart('v'), out _)) throw new Exception("请填写版本号");
                var dst = Core(engine, input.Text.Trim());
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                var tmp = dst + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await Task.Run(() => entry.ExtractToFile(tmp));
                    using (var reader = new BinaryReader(File.OpenRead(tmp)))
                    {
                        if (reader.ReadUInt16() != 0x5a4d) throw new InvalidDataException("无效的 EXE");
                        reader.BaseStream.Position = 60;
                        reader.BaseStream.Position = reader.ReadInt32();
                        if (reader.ReadUInt32() != 0x4550 || reader.ReadUInt16() != 0x8664) throw new InvalidDataException("仅支持 Windows x64 内核");
                    }
                    if (File.Exists(dst) && Digest(dst) != Digest(tmp)) throw new IOException("该版本已存在且文件内容不同");
                    if (!File.Exists(dst)) File.Move(tmp, dst);
                    var root = Core(engine, "默认"); if (!File.Exists(root)) File.Copy(dst, root);
                    Render();
                }
                finally { File.Delete(tmp); }
            }
        }
        catch (Exception ex) { EngineNotice(ex.Message); }
    }
    async void RemoveEngine(string engine, string file)
    {
        try
        {
            var root = Core(engine, "默认");
            var hash = Digest(file);
            var targets = new List<string> { file };
            if (file != root && File.Exists(root) && Digest(root) == hash) targets.Add(root);
            var paths = string.Join(Environment.NewLine, targets.Select(x => Path.GetRelativePath(Root, x)));
            var message = "将删除以下内核文件" + Environment.NewLine + paths;
            if (targets.Contains(root)) message += "\n移除后请重新设置默认内核。";
            if (await Dialog("移除内核", Label(message), "移除").ShowAsync() != ContentDialogResult.Primary) return;
            if (active.Values.Any(p => targets.Contains(p.StartInfo.FileName, StringComparer.OrdinalIgnoreCase)))
                throw new IOException("请先停止使用此内核的隧道");
            if (targets.Any(path => Digest(path) != hash)) throw new IOException("内核已改变，请重新选择");
            var staged = new Dictionary<string, string>();
            var previous = new Dictionary<string, string>(prefs.Versions);
            try
            {
                foreach (var path in targets)
                {
                    var temporary = path + "." + Guid.NewGuid().ToString("N") + ".pending";
                    File.Move(path, temporary);
                    staged.Add(path, temporary);
                }
                foreach (var id in Records.Where(id => targets.Contains(Binary(id), StringComparer.OrdinalIgnoreCase)))
                    prefs.Versions.Remove(id);
                Persist();
            }
            catch
            {
                prefs.Versions = previous;
                foreach (var pair in staged) File.Move(pair.Value, pair.Key);
                throw;
            }
            foreach (var path in staged.Values) File.Delete(path);
            if (file != root)
            {
                var folder = Path.GetDirectoryName(file)!;
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
            Render();
        }
        catch (Exception ex) { EngineNotice(ex.Message); }
    }

    StackPanel EngineActions(string engine, string file, Button action)
    {
        var panel = new StackPanel { Orientation = Microsoft.UI.Xaml.Controls.Orientation.Horizontal, Spacing = 8 };
        panel.Children.Add(Btn("移除", () => RemoveEngine(engine, file)));
        panel.Children.Add(action);
        return panel;
    }

    void Engines()
    {
        Tools.Children.Add(Btn("导入内核", ImportEngine));
        foreach (var engine in new[] { "frpc", "cloudflared" })
        {
            var path = Core(engine, "默认");
            Body.Children.Add(Label(engine == "frpc" ? "FRP 客户端" : "Cloudflare Tunnel", 20));
            var fetch = FetchButton(engine);
            Row(engine + ".exe", File.Exists(path) ? "默认内核   ·   " + File.GetLastWriteTime(path).ToString("yyyy-MM-dd") : "尚未安装   ·   按需下载", File.Exists(path) ? EngineActions(engine, path, fetch) : fetch);
            var folder = Path.Combine(Root, "cores", engine);
            if (!Directory.Exists(folder)) continue;
            var hash = File.Exists(path) ? Digest(path) : null;
            foreach (var dir in Directory.EnumerateDirectories(folder))
            {
                var file = Path.Combine(dir, engine + ".exe");
                if (!File.Exists(file)) continue;
                var current = hash != null && Digest(file) == hash;
                var button = Btn(current ? "当前默认" : "设为默认", () => SetDefault(engine, file)); button.IsEnabled = !current;
                Row(Path.GetFileName(dir), Path.GetRelativePath(Root, file), EngineActions(engine, file, button));
            }
        }
    }
    async void SetDefault(string engine, string file)
    {
        try
        {
            if (await Dialog("切换默认版本", Label("当前默认内核将被替换，请先停止对应隧道。"), "替换").ShowAsync() != ContentDialogResult.Primary) return;
            if (active.Keys.Any(k => Engine(k) == engine)) throw new Exception("请先停止对应隧道");
            var dst = Core(engine, "默认");
            File.Copy(file, dst + ".new", true); File.Move(dst + ".new", dst, true); Render();
        }
        catch (Exception ex) { EngineNotice(ex.Message); }
    }
    async void Install(string engine, Button button)
    {
        if (!downloading.Add(engine)) return;
        button.IsEnabled = false; button.Content = "获取中";
        try
        {
            bool frp = engine == "frpc";
            var repo = frp ? "fatedier/frp" : "cloudflare/cloudflared";
            using var doc = JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/" + repo + "/releases?per_page=15"));
            var available = new Dictionary<string, JsonElement>();
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.GetProperty("prerelease").GetBoolean() || rel.GetProperty("draft").GetBoolean()) continue;
                var version = rel.GetProperty("tag_name").GetString()!.TrimStart('v');
                if (!Version.TryParse(version, out _)) continue;
                var expected = frp ? "frp_" + version + "_windows_amd64.zip" : "cloudflared-windows-amd64.exe";
                foreach (var asset in rel.GetProperty("assets").EnumerateArray())
                    if (asset.GetProperty("name").GetString() == expected) available[version] = asset;
            }
            if (available.Count == 0) throw new Exception("没有可用的 Windows x64 版本");
            var combo = new ComboBox { Header = repo, ItemsSource = available.Keys.ToList(), SelectedIndex = 0 };
            if (tab != "内核" || locked) return;
            var dialog = Dialog("下载 " + engine, combo, "下载");
            dialog.Opened += (_, _) => { button.Content = L("获取版本"); button.IsEnabled = true; };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            var v = (string)combo.SelectedItem;
            var a = available[v];
            var url = a.GetProperty("browser_download_url").GetString()!;
            if (!url.StartsWith("https://github.com/" + repo + "/releases/download/", StringComparison.Ordinal)) throw new Exception("来源异常");
            var hash = a.GetProperty("digest").GetString();
            if (hash == null || !hash.StartsWith("sha256:")) throw new Exception("缺少 SHA-256 摘要");
            button.Content = "下载中"; button.IsEnabled = false;
            var bytes = await http.GetByteArrayAsync(url);
            if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash[7..], StringComparison.OrdinalIgnoreCase)) throw new Exception("SHA-256 校验失败");
            var dst = Core(engine, v);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            var tmp = dst + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (frp)
                {
                    using var zip = new ZipArchive(new MemoryStream(bytes));
                    zip.Entries.Single(x => x.Name == "frpc.exe").ExtractToFile(tmp);
                }
                else await File.WriteAllBytesAsync(tmp, bytes);
                File.Move(tmp, dst);
                var root = Core(engine, "默认"); if (!File.Exists(root)) File.Copy(dst, root);
            }
            finally { File.Delete(tmp); }
            if (tab == "内核") Render();
            EngineNotice("已验证并安装 " + engine + " " + v);
        }
        catch (Exception ex) { EngineNotice(ex.Message); }
        finally { downloading.Remove(engine); button.Content = L("获取版本"); button.IsEnabled = true; if (tab == "内核") Render(); }
    }
}
