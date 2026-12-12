using System.Text.Json;
using System.Diagnostics;
using System.Net;
using Microsoft.UI.Xaml.Controls;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    bool checking;
    static void Healthy()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length != 3 || args[1] != "--updated" || !Guid.TryParseExact(args[2], "N", out _)) return;
        var dir = Path.Combine(Data, "updates", args[2]);
        if (Directory.Exists(dir)) File.WriteAllText(Path.Combine(dir, "ready"), "ok");
    }
    async void CheckUpdate()
    {
        if (checking) return;
        checking = true;
        var status = Label("正在检查稳定版本…"); Body.Children.Add(status);
        try
        {
            using var response = await http.GetAsync($"https://api.github.com/repos/{Trust.Source}/releases/latest");
            if (response.StatusCode == HttpStatusCode.NotFound) { Warn("仓库暂未提供正式版本，或当前不可访问。"); return; }
            response.EnsureSuccessStatusCode();
            using var release = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
            var tag = release.RootElement.GetProperty("tag_name").GetString()!;
            if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var next) || next <= Trust.Installed) { Warn("未发现更新"); return; }
            if (Trust.PublicKey.Length == 0) throw new Exception("当前构建未配置发行公钥，无法安装更新。");
            var edition = File.ReadAllText(Path.Combine(Root, "edition.txt")).Trim();
            if (edition is not ("Lite" or "Full")) throw new Exception("无法判断发行包类型");
            var url = $"https://github.com/{Trust.Source}/releases/download/{tag}/";
            var manifest = await http.GetByteArrayAsync(url + "manifest.json");
            var signature = await http.GetByteArrayAsync(url + "manifest.sig");
            var pack = Release.Verify(manifest, signature, Trust.PublicKey, edition, Trust.Installed, tag);
            if (locked || await Dialog("发现新版本 " + tag, Label($"{edition}  ·  {pack.Size / 1048576.0:F1} MB\n下载后客户端会重新启动。保留当前配置和内核。"), "下载并安装").ShowAsync() != ContentDialogResult.Primary) return;
            if (active.Count != 0) throw new Exception("请先停止全部隧道");
            var job = Path.Combine(Data, "updates", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(job);
            File.WriteAllBytes(Path.Combine(job, "manifest.json"), manifest);
            File.WriteAllBytes(Path.Combine(job, "manifest.sig"), signature);
            var zip = Path.Combine(job, "package.zip");
            using (var input = await http.GetStreamAsync(url + pack.File))
            using (var output = File.Create(zip))
            {
                var buffer = new byte[131072]; int count;
                while ((count = await input.ReadAsync(buffer)) != 0)
                {
                    if (output.Position + count > pack.Size) throw new Exception("下载超出清单大小");
                    await output.WriteAsync(buffer.AsMemory(0, count));
                    status.Text = $"正在下载  {output.Position * 100 / pack.Size}%";
                }
                output.Position = 0; Release.Check(output, pack);
            }
            if (active.Count != 0 || locked) throw new Exception("客户端运行状态已变更，请重新检查更新");
            foreach (var file in Directory.GetFiles(Path.Combine(Root, "updater"))) File.Copy(file, Path.Combine(job, Path.GetFileName(file)));
            Process.Start(new ProcessStartInfo(Path.Combine(job, "Updater.exe")) { WorkingDirectory = job, ArgumentList = { Environment.ProcessId.ToString(), edition, tag } });
            exiting = true; MainWindow.Current.Close();
        }
        catch (Exception ex) { Warn(ex.Message); }
        finally { checking = false; Body.Children.Remove(status); }
    }
}
