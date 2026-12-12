using System.Diagnostics;
using System.IO.Compression;
using FrpcWinUI;

if (args.Length != 3 || !int.TryParse(args[0], out int pid) || args[1] is not ("Full" or "Lite")) return 2;
var job = new DirectoryInfo(AppContext.BaseDirectory);
if (job.Parent?.Name != "updates" || job.Parent.Parent?.Name != "data" || !Guid.TryParseExact(job.Name, "N", out _)) return 2;
string root = job.Parent.Parent.Parent!.FullName;
string Job(string file) => Path.Combine(job.FullName, file);
var changes = new List<(string dest, string backup, bool existed)>();
Process? child = null;
bool stopped = false;
try
{
    var package = Release.Verify(File.ReadAllBytes(Job("manifest.json")), File.ReadAllBytes(Job("manifest.sig")), Trust.PublicKey, args[1], Trust.Installed, args[2]);
    using var stream = File.OpenRead(Job("package.zip"));
    Release.Check(stream, package);
    using var archive = new ZipArchive(stream);
    if (archive.Entries.Sum(x => x.Length) > 1_500_000_000) throw new Exception("解压大小异常");
    var stage = Job("stage");
    archive.ExtractToDirectory(stage);
    if (!File.Exists(Path.Combine(stage, "FrpcWinUI.exe")) || File.ReadAllText(Path.Combine(stage, "edition.txt")).Trim() != args[1]) throw new Exception("安装文件不完整");
    var files = Directory.GetFiles(stage, "*", SearchOption.AllDirectories).Select(x => Path.GetRelativePath(stage, x)).Where(name =>
        !new[] { "data", "cores", "frpc.exe", "cloudflared.exe" }.Contains(name.Split(Path.DirectorySeparatorChar)[0], StringComparer.OrdinalIgnoreCase)).ToArray();
    try
    {
        using var parent = Process.GetProcessById(pid);
        if (!parent.WaitForExit(30000)) throw new Exception("等待主程序退出超时");
    }
    catch (ArgumentException) { }
    stopped = true;
    foreach (var name in files)
    {
        var dest = Path.Combine(root, name);
        var backup = Job(Path.Combine("backup", name));
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        var exists = File.Exists(dest);
        if (exists) File.Move(dest, backup);
        changes.Add((dest, backup, exists));
        File.Move(Path.Combine(stage, name), dest);
    }
    child = Process.Start(new ProcessStartInfo(Path.Combine(root, "FrpcWinUI.exe")) { WorkingDirectory = root, ArgumentList = { "--updated", job.Name } })!;
    for (int i = 0; i < 200; i++)
    {
        if (child.HasExited) break;
        if (File.Exists(Job("ready"))) return 0;
        Thread.Sleep(150);
    }
    throw new Exception("新版本启动失败");
}
catch (Exception ex)
{
    File.WriteAllText(Job("failure.txt"), ex.Message);
    if (child is { HasExited: false }) { child.Kill(true); child.WaitForExit(); }
    foreach (var change in changes.AsEnumerable().Reverse())
    {
        if (change.existed) File.Move(change.backup, change.dest, true); else File.Delete(change.dest);
    }
    if (stopped) Process.Start(new ProcessStartInfo(Path.Combine(root, "FrpcWinUI.exe")) { WorkingDirectory = root });
    return 1;
}
