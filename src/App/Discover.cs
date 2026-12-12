using Microsoft.UI.Xaml.Controls;
using Windows.Devices.Enumeration;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    DeviceWatcher? discovery;
    void StopDiscovery()
    {
        var watcher = discovery; discovery = null;
        if (watcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
    }
    void Discover()
    {
        var filter = new TextBox { PlaceholderText = L("筛选本地服务") };
        var status = Label("DNS-SD   ·   " + L("等待刷新"));
        Body.Children.Add(filter); Body.Children.Add(status);
        var services = new Dictionary<string, DeviceInformation>();
        const string portKey = "System.Devices.Dnssd.PortNumber", hostKey = "System.Devices.Dnssd.HostName", typeKey = "System.Devices.Dnssd.ServiceName";
        void Display()
        {
            if (tab != "发现" || !Body.Children.Contains(filter)) return;
            while (Body.Children.Count > 2) Body.Children.RemoveAt(2);
            status.Text = $"DNS-SD    ·    {services.Count}";
            foreach (var s in services.Values)
            {
                string Read(string key) => s.Properties.TryGetValue(key, out var obj) ? obj?.ToString() ?? "" : "";
                var host = Read(hostKey).TrimEnd('.'); var port = Read(portKey);
                string detail = Read(typeKey) + "    " + host + ":" + port;
                if (!(detail + s.Name).Contains(filter.Text, StringComparison.OrdinalIgnoreCase)) continue;
                var btn = Btn("创建草稿", () => Form(null, false, host, port));
                btn.IsEnabled = host.Length > 0 && ushort.TryParse(port, out _);
                Row(s.Name, detail, btn);
            }
        }
        filter.TextChanged += (_, _) => Display();
        Tools.Children.Add(Btn("刷新", () =>
        {
            try
            {
                StopDiscovery(); services.Clear(); Display();
                var watcher = DeviceInformation.CreateWatcher("System.Devices.AepService.ProtocolId:=\"{4526e8c1-8aac-4153-9b16-55e86ada0e54}\"", new[] { portKey, hostKey, typeKey }, DeviceInformationKind.AssociationEndpointService);
                discovery = watcher;
                void Change(Action action) => DispatcherQueue.TryEnqueue(() => { if (discovery != watcher) return; action(); Display(); });
                watcher.Added += (_, s) => Change(() => services[s.Id] = s);
                watcher.Removed += (_, s) => Change(() => services.Remove(s.Id));
                watcher.Updated += (_, s) => Change(() => { if (services.TryGetValue(s.Id, out var device)) device.Update(s); });
                watcher.EnumerationCompleted += (_, _) => Change(() => { });
                watcher.Start();
            }
            catch (Exception ex) { Warn(ex.Message); }
        }, true));
        Tools.Children.Add(Btn("停止", () => { StopDiscovery(); status.Text = L("已停止"); }));
    }
}
