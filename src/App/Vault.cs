using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using Microsoft.UI.Xaml.Controls;
namespace FrpcWinUI;

internal static class Vault
{
    public static async Task<byte[]> Derive(string password, byte[] salt)
    {
        var bytes = Encoding.UTF8.GetBytes(password);
        try
        {
            using var argon = new Argon2id(bytes) { Salt = salt, Iterations = 3, MemorySize = 65536, DegreeOfParallelism = 4 };
            return await argon.GetBytesAsync(32);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    public static byte[] Seal(byte[] key, string text, string id)
    {
        var data = Encoding.UTF8.GetBytes(text);
        try
        {
            var box = new byte[data.Length + 28];
            RandomNumberGenerator.Fill(box.AsSpan(0, 12));
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(box.AsSpan(0, 12), data, box.AsSpan(28), box.AsSpan(12, 16), Encoding.UTF8.GetBytes(id));
            return box;
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }
    public static string Open(byte[] key, byte[] box, string id)
    {
        if (box.Length < 28) throw new CryptographicException();
        var data = new byte[box.Length - 28];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(box.AsSpan(0, 12), box.AsSpan(28), box.AsSpan(12, 16), data, Encoding.UTF8.GetBytes(id));
            return Encoding.UTF8.GetString(data);
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }
}
public sealed partial class MainPage
{
    byte[]? master;
    static string Marker => Path.Combine(Data, "master.bin");
    bool Protected => File.Exists(Marker);
    byte[] Key => master ?? throw new Exception("请先在设置中解锁主密码");
    string ReadProfile(string k)
    {
        var path = ConfigPath(k);
        if (File.Exists(path + ".vault")) return Vault.Open(Key, File.ReadAllBytes(path + ".vault"), k);
        return File.ReadAllText(path);
    }
    void WriteProfile(string k, string value)
    {
        Parse(k, value);
        var path = ConfigPath(k);
        bool encrypt = Protected || File.Exists(path + ".vault");
        var target = encrypt ? path + ".vault" : path;
        var tmp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        if (encrypt) File.WriteAllBytes(tmp, Vault.Seal(Key, value, k)); else File.WriteAllText(tmp, value);
        File.Move(tmp, target, true);
        if (encrypt) { File.Delete(path); File.Delete(path + ".bak"); }
    }
    async void Unlock()
    {
        try
        {
            bool existing = Protected;
            var stack = new StackPanel { Spacing = 10 };
            var password = new PasswordBox { Header = "主密码" };
            stack.Children.Add(password);
            var confirm = new PasswordBox { Header = "确认主密码" };
            if (!existing)
            {
                stack.Children.Add(confirm);
                stack.Children.Add(Label("加密已登记的配置。原始导入文件及外部引用不受保护。忘记密码无法恢复。运行时 frpc 需要临时明文。"));
            }
            if (await Dialog(existing ? "解锁配置" : "启用主密码", stack, existing ? "解锁" : "加密").ShowAsync() != ContentDialogResult.Primary) return;
            if (!existing && (password.Password.Length < 8 || password.Password != confirm.Password)) throw new Exception("请确保密码一致且至少 8 位");
            if (active.Count != 0) throw new Exception("请先停止全部实例");
            var header = existing ? File.ReadAllBytes(Marker) : RandomNumberGenerator.GetBytes(16);
            var candidate = await Vault.Derive(password.Password, header[..16]);
            if (existing)
            {
                var wrapped = Vault.Open(candidate, header[16..], "master");
                if (wrapped != "Frpc WinUI")
                {
                    CryptographicOperations.ZeroMemory(candidate);
                    candidate = Convert.FromBase64String(wrapped);
                }
            }
            else
            {
                var random = RandomNumberGenerator.GetBytes(32);
                File.WriteAllBytes(Marker + ".tmp", [.. header, .. Vault.Seal(candidate, Convert.ToBase64String(random), "master")]);
                CryptographicOperations.ZeroMemory(candidate); candidate = random;
                File.Move(Marker + ".tmp", Marker);
            }
            master = candidate;
            foreach (var k in prefs.Files)
            {
                var path = ConfigPath(k);
                if (File.Exists(path)) WriteProfile(k, ReadProfile(k));
            }
            Render(); AutoStart();
        }
        catch (CryptographicException) { Warn("主密码不正确或密文已损坏"); }
        catch (Exception ex) { Warn("操作未完成，请检查配置并重试。" + ex.Message); }
    }
    async void ChangeMaster()
    {
        try
        {
            if (active.Count > 0) throw new Exception("请先停止全部实例");
            var p = new StackPanel { Spacing = 10 };
            var old = new PasswordBox { Header = "当前主密码" };
            var next = new PasswordBox { Header = "新主密码（至少 8 位）" };
            var confirm = new PasswordBox { Header = "确认新主密码" };
            p.Children.Add(old); p.Children.Add(next); p.Children.Add(confirm);
            var d = Dialog("管理主密码", p, "更改密码"); d.SecondaryButtonText = "关闭加密";
            var result = await d.ShowAsync();
            if (result == ContentDialogResult.None) return;
            var header = File.ReadAllBytes(Marker);
            var check = await Vault.Derive(old.Password, header[..16]);
            try { Vault.Open(check, header[16..], "master"); } finally { CryptographicOperations.ZeroMemory(check); }
            if (result == ContentDialogResult.Primary)
            {
                if (next.Password.Length < 8 || next.Password != confirm.Password) throw new Exception("请确保密码一致且至少 8 位");
                var salt = RandomNumberGenerator.GetBytes(16);
                var wrapper = await Vault.Derive(next.Password, salt);
                try
                {
                    File.WriteAllBytes(Marker + ".tmp", [.. salt, .. Vault.Seal(wrapper, Convert.ToBase64String(Key), "master")]);
                    File.Move(Marker + ".tmp", Marker, true);
                }
                finally { CryptographicOperations.ZeroMemory(wrapper); }
                Warn("主密码已更新");
            }
            else
            {
                if (await Dialog("关闭加密", Label("本目录中的受管配置将恢复为明文，包括已移出列表的配置。请确保目录安全。"), "解密").ShowAsync() != ContentDialogResult.Primary) return;
                if (active.Count > 0) throw new Exception("请先停止全部实例");
                var paths = Directory.GetFiles(Data, "*.vault", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint });
                var staged = new List<(string temp, string path)>();
                try
                {
                    foreach (var path in paths)
                    {
                        var name = path[..^6];
                        var id = prefs.Files.FirstOrDefault(f => ConfigPath(f).Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Path.GetRelativePath(Root, name);
                        var raw = Vault.Open(Key, File.ReadAllBytes(path), id);
                        if (File.Exists(name) && File.ReadAllText(name) != raw) throw new IOException("发现同名明文文件，已取消。");
                        var tmp = name + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        staged.Add((tmp, name)); File.WriteAllText(tmp, raw);
                    }
                    foreach (var (tmp, name) in staged) File.Move(tmp, name, true);
                    foreach (var path in paths) File.Delete(path);
                    File.Delete(Marker); Lock();
                }
                finally { foreach (var (tmp, _) in staged) File.Delete(tmp); }
            }
        }
        catch (CryptographicException) { Warn("主密码不正确或密文已损坏"); }
        catch (Exception ex) { Warn(ex.Message); }
    }
    void Lock()
    {
        if (active.Count > 0) { Warn("请先停止全部实例"); return; }
        if (master != null) CryptographicOperations.ZeroMemory(master);
        master = null;
        Render();
    }
    sealed class RuntimeFile(string path, bool temporary = false) : IDisposable
    {
        public string Path => path;
        public void Dispose()
        {
            if (temporary) try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
    RuntimeFile Materialize(string k)
    {
        var path = ConfigPath(k);
        if (!File.Exists(path + ".vault")) return new(path);
        var text = ReadProfile(k);
        var tmp = Path.Combine(Path.GetDirectoryName(path)!, ".runtime-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N") + Path.GetExtension(path));
        var file = new RuntimeFile(tmp, true);
        try
        {
            using var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(Encoding.UTF8.GetBytes(text)); return file;
        }
        catch { file.Dispose(); throw; }
    }
    void Cleanup()
    {
        foreach (var k in prefs.Files)
        {
            try
            {
                var path = ConfigPath(k);
                var folder = Path.GetDirectoryName(path)!;
                if (!Directory.Exists(folder)) continue;
                foreach (var tmp in Directory.EnumerateFiles(folder, ".runtime-*-*" + Path.GetExtension(path)))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(Path.GetFileName(tmp), @"^\.runtime-(\d+)-[a-f0-9]{32}\.(toml|yml|yaml|json)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (!m.Success || !int.TryParse(m.Groups[1].Value, out int pid)) continue;
                    try { using var owner = System.Diagnostics.Process.GetProcessById(pid); }
                    catch (ArgumentException) { File.Delete(tmp); }
                }
            }
            catch (Exception ex) { Warn(ex.Message); }
        }
    }
    void AutoStart()
    {
        if (Protected && master == null) return;
        if (prefs.AutoConnect) foreach (var k in prefs.Files.Where(prefs.Auto.Contains)) Start(k);
    }
}
