using System.Security.Cryptography;
using System.Text.Json;
using FrpcWinUI;
using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
var pub = Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo());
void Reject(Action action, string name)
{
    try { action(); }
    catch (Exception e) when (e is InvalidDataException or InvalidOperationException or CryptographicException) { Console.WriteLine(name + " rejected"); return; }
    throw new Exception(name + " accepted");
}
foreach (var flavor in new[] { "Lite", "Full" })
{
    byte[] bytes = [3, 4, 5];
    var pack = new Package(flavor, "x64", $"Frpc-WinUI-0.0.2-x64-{flavor}.zip", Convert.ToHexString(SHA256.HashData(bytes)), 3);
    var data = JsonSerializer.SerializeToUtf8Bytes(new Release("0.0.2", [pack]));
    var sig = signer.SignData(data, HashAlgorithmName.SHA256);
    var item = Release.Verify(data, sig, pub, flavor, Trust.Installed, "v0.0.2");
    Release.Check(new MemoryStream(bytes), item);
    Reject(() => Release.Verify(data, sig, pub, flavor, new Version(0, 0, 3), "v0.0.2"), "downgrade");
    Reject(() => Release.Verify(data, sig, pub, flavor == "Full" ? "Lite" : "Full", Trust.Installed, "v0.0.2"), "wrong edition");
    Reject(() => Release.Check(new MemoryStream([3, 5, 4]), item), "corrupt ZIP");
    sig[0] ^= 1;
    Reject(() => Release.Verify(data, sig, pub, flavor, Trust.Installed, "v0.0.2"), "invalid signature");
    var other = JsonSerializer.SerializeToUtf8Bytes(new Release("0.0.2", [pack with { Arch = "arm64" }]));
    Reject(() => Release.Verify(other, signer.SignData(other, HashAlgorithmName.SHA256), pub, flavor, Trust.Installed, "v0.0.2"), "wrong CPU");
    Console.WriteLine(flavor + " PASS");
}
