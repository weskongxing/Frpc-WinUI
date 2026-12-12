using System.Security.Cryptography;
using System.Text.Json;
namespace FrpcWinUI;

internal record Package(string Flavor, string Arch, string File, string Sha256, long Size);
internal record Release(string Version, Package[] Packages)
{
    public static Package Verify(byte[] manifest, byte[] signature, string publicKey, string edition, System.Version installed, string tag)
    {
        using var signer = ECDsa.Create();
        signer.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
        if (!signer.VerifyData(manifest, signature, HashAlgorithmName.SHA256)) throw new InvalidDataException("更新清单签名无效");
        var release = JsonSerializer.Deserialize<Release>(manifest) ?? throw new InvalidDataException();
        var next = System.Version.Parse(release.Version);
        if (next <= installed || tag != "v" + release.Version || next.ToString(3) != release.Version) throw new InvalidDataException("版本不匹配");
        var item = release.Packages.Single(x => x.Arch == "x64" && x.Flavor == edition);
        if (item.File != $"Frpc-WinUI-{release.Version}-x64-{edition}.zip" || item.Size is <= 0 or > 600_000_000 || item.Sha256.Length != 64) throw new InvalidDataException("包信息异常");
        return item;
    }
    public static void Check(Stream file, Package item)
    {
        if (file.Length != item.Size || !Convert.ToHexString(SHA256.HashData(file)).Equals(item.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("发行包内容不匹配");
        file.Position = 0;
    }
}
