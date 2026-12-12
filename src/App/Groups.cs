using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;

namespace FrpcWinUI;

public sealed partial class MainPage
{
    sealed record Session(string Common, string Digest, string[] Members, int Port, string Password);
    sealed record GroupPlan(string Text, Session Session);
    readonly Dictionary<string, Session> sessions = new();
    readonly HashSet<RuntimeFile> reloading = new();
    bool connected, syncing, requested;
    static readonly HttpClient admin = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(4) };

    bool Enabled(string key) => prefs.Auto.Contains(key) && prefs.Servers.Contains(prefs.Links.GetValueOrDefault(key, ""));
    bool IsRunning(string key) => sessions.Values.Any(session => session.Members.Contains(key));
    async void LaunchClick(object sender, RoutedEventArgs args)
    {
        if (active.Count == 0 && !prefs.Files.Any(Enabled))
        {
            var dialog = Dialog("提示", Label("请先启用隧道"), "");
            dialog.CloseButtonText = L("确定");
            await dialog.ShowAsync();
            return;
        }
        SetConnected(!connected && active.Count == 0);
    }

    void SetConnected(bool value)
    {
        if (locked) return;
        if (value && Protected && master == null) { Warn("请先解锁配置"); return; }
        connected = value && prefs.Files.Any(Enabled);
        SyncGroups();
    }

    static string ConfigHash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    GroupPlan Plan(string server, string[] members)
    {
        var raw = ReadProfile(server);
        if (Cloud(server)) return new("", new(ConfigHash(raw), "", members, 0, ""));
        var common = Model(server, raw);
        var proxies = new JsonArray();
        var visitors = new JsonArray();
        var names = new HashSet<string>();
        foreach (var key in members)
        {
            var config = Model(key, ReadProfile(key));
            foreach (var (field, value) in config)
            {
                if (field is "proxies" or "visitors")
                {
                    foreach (var rule in value!.AsArray())
                    {
                        var name = rule?["name"]?.ToString() ?? "";
                        if (!names.Add(field + "/" + name)) throw new IOException("规则名称重复 · " + name);
                        (field == "proxies" ? proxies : visitors).Add(rule?.DeepClone());
                    }
                    continue;
                }
                if (common.ContainsKey(field) && !JsonNode.DeepEquals(common[field], value))
                    throw new IOException("公共配置冲突 · " + field);
                common[field] = value?.DeepClone();
            }
        }
        var hash = ConfigHash(common.ToJsonString());
        int port = 0;
        var password = "";
        if (!common.ContainsKey("webServer"))
        {
            if (sessions.TryGetValue(server, out var old) && old.Port > 0)
            {
                port = old.Port;
                password = old.Password;
            }
            else
            {
                using var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                port = ((IPEndPoint)listener.LocalEndpoint).Port;
                password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            }
            common["webServer"] = new JsonObject
            {
                ["addr"] = "127.0.0.1", ["port"] = port, ["user"] = "frpcwinui", ["password"] = password
            };
        }
        common["proxies"] = proxies;
        common["visitors"] = visitors;
        var text = common.ToJsonString();
        return new(text, new(hash, ConfigHash(text), members, port, password));
    }

    async Task<bool> Reload(string server, Session current, GroupPlan plan)
    {
        if (current.Port == 0 || !pendingFiles.TryGetValue(server, out var file)) return false;
        try
        {
            // The core reads the original path on reload. Keep plaintext only during the request.
            reloading.Add(file);
            file.Dispose();
            using (var output = new FileStream(file.Path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                output.Write(Encoding.UTF8.GetBytes(plan.Text));
            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{current.Port}/api/reload");
            request.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes("frpcwinui:" + current.Password)));
            using var response = await admin.SendAsync(request);
            if (!response.IsSuccessStatusCode) return false;
            Log(NameOf(server) + "   已热重载");
            return true;
        }
        catch (Exception ex) { Log(NameOf(server) + "   热重载失败 · " + ex.Message); return false; }
        finally { reloading.Remove(file); file.Dispose(); }
    }

    async Task StopGroup(string server)
    {
        if (!active.TryGetValue(server, out var process)) return;
        if (!process.HasExited) process.Kill(true);
        for (int i = 0; i < 200 && active.ContainsKey(server); i++) await Task.Delay(25);
        if (active.ContainsKey(server)) throw new IOException("等待内核停止超时");
        if (!prefs.Servers.Contains(server)) RemoveEmptyProfileFolder(ConfigPath(server));
    }

    async void SyncGroups()
    {
        requested = true;
        if (syncing) return;
        syncing = true;
        try
        {
            while (requested && !exiting)
            {
                requested = false;
                var groups = prefs.Files.Where(Enabled).GroupBy(ServerFor).ToDictionary(g => g.Key, g => g.ToArray());
                foreach (var server in active.Keys.Union(groups.Keys).ToArray())
                {
                    if (requested || exiting) break;
                    try
                    {
                        if (!connected || !groups.TryGetValue(server, out var members))
                        {
                            await StopGroup(server);
                            continue;
                        }
                        var plan = Plan(server, members);
                        if (sessions.TryGetValue(server, out var current))
                        {
                            if (current.Common == plan.Session.Common &&
                                (current.Digest == plan.Session.Digest || await Reload(server, current, plan)))
                            {
                                if (active.ContainsKey(server)) sessions[server] = plan.Session;
                                continue;
                            }
                            await StopGroup(server);
                        }
                        if (!requested) Start(server, plan);
                    }
                    catch (Exception ex)
                    {
                        Warn(NameOf(server) + " · " + ex.Message);
                        if (sessions.TryGetValue(server, out var stale) && stale.Members.Any(k => !Enabled(k) || prefs.Links[k] != server))
                            Stop(active[server]);
                    }
                }
            }
        }
        finally
        {
            syncing = false;
            if (active.Count == 0) connected = false;
            Refresh();
        }
    }
}
