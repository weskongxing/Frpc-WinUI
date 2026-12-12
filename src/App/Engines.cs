using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.UI.Xaml.Controls;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    static readonly HttpClient http = new() { Timeout = TimeSpan.FromMinutes(4), DefaultRequestHeaders = { { "User-Agent", "Frpc-WinUI/0.0.1" } } };
    bool downloading;
    void Engines()
    {
        foreach (var engine in new[] { "frpc", "cloudflared" })
        {
            var path = Core(engine, "默认");
            Body.Children.Add(Label(engine == "frpc" ? "FRP 客户端" : "Cloudflare Tunnel", 20));
            Row(engine + ".exe", File.Exists(path) ? "默认内核   ·   " + File.GetLastWriteTime(path).ToString("yyyy-MM-dd") : "尚未安装   ·   按需下载", Btn("获取版本", () => Install(engine), true));
            var folder = Path.Combine(Root, "cores", engine);
            if (!Directory.Exists(folder)) continue;
            foreach (var dir in Directory.EnumerateDirectories(folder))
            {
                var file = Path.Combine(dir, engine + ".exe");
                if (!File.Exists(file)) continue;
                Row(Path.GetFileName(dir), Path.GetRelativePath(Root, file), Btn("设为默认", () => SetDefault(engine, file)));
            }
        }
        Body.Children.Add(Label("下载源为上游 GitHub Releases。已下载版本可在实例菜单中单独选择。"));
    }
    async void SetDefault(string engine, string file)
    {
        try
        {
            if (await Dialog("切换默认版本", Label("当前默认内核将被替换，请先停止对应实例。"), "替换").ShowAsync() != ContentDialogResult.Primary) return;
            if (active.Keys.Any(k => Engine(k) == engine)) throw new Exception("请先停止对应实例");
            var dst = Core(engine, "默认");
            File.Copy(file, dst + ".new", true); File.Move(dst + ".new", dst, true); Render();
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    async void Install(string engine)
    {
        if (downloading) return;
        downloading = true;
        var progress = Label("正在查询发行版本…"); Body.Children.Add(progress);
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
            if (await Dialog("下载 " + engine, combo, "下载").ShowAsync() != ContentDialogResult.Primary) return;
            var v = (string)combo.SelectedItem;
            var a = available[v];
            var url = a.GetProperty("browser_download_url").GetString()!;
            if (!url.StartsWith("https://github.com/" + repo + "/releases/download/", StringComparison.Ordinal)) throw new Exception("来源异常");
            var hash = a.GetProperty("digest").GetString();
            if (hash == null || !hash.StartsWith("sha256:")) throw new Exception("缺少 SHA-256 摘要");
            progress.Text = "正在下载 " + engine + " " + v;
            var bytes = await http.GetByteArrayAsync(url);
            if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash[7..], StringComparison.OrdinalIgnoreCase)) throw new Exception("SHA-256 校验失败");
            var dst = File.Exists(Core(engine, "默认")) ? Core(engine, v) : Core(engine, "默认");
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
            }
            finally { File.Delete(tmp); }
            if (tab == "内核") Render();
            Warn("已验证并安装 " + engine + " " + v);
        }
        catch (Exception ex) { Warn(ex.Message); }
        finally { downloading = false; Body.Children.Remove(progress); }
    }
}
