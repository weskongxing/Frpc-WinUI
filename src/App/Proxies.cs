using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace FrpcWinUI;

public sealed partial class MainPage
{
    static void Optional(JsonObject target, string key, string text)
    {
        if (text.Length == 0) target.Remove(key);
        else target[key] = text;
    }

    static void Values(JsonObject target, string key, string text)
    {
        var values = text.Split([',', '，', '\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (values.Length == 0) target.Remove(key);
        else target[key] = JsonSerializer.SerializeToNode(values);
    }

    static int Port(TextBox field, int minimum = 1)
    {
        if (int.TryParse(field.Text, out var n) && n >= minimum && n <= 65535) return n;
        throw new Exception($"{field.Header} 应为 {minimum}–65535");
    }

    static StackPanel Section(StackPanel parent, string title)
    {
        var panel = new StackPanel { Spacing = 10 };
        parent.Children.Add(new Expander { Header = L(title), Content = panel, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
        return panel;
    }

    Func<string, JsonObject> ProxyFields(StackPanel panel, JsonObject source)
    {
        string Get(string key, string fallback = "") => source[key]?.ToString() ?? fallback;
        string ListText(string key) => source[key] is JsonArray list ? string.Join(", ", list.Select(x => x?.ToString())) : "";
        ComboBox PickValue(StackPanel parent, string label, string[] options, string value)
        {
            var box = new ComboBox { ItemsSource = options, SelectedIndex = Math.Max(0, Array.IndexOf(options, value)) };
            Selector(parent, label, box);
            return box;
        }
        var type = PickValue(panel, "代理协议", ["tcp", "udp", "http", "https", "stcp", "sudp", "xtcp", "tcpmux"], Get("type", "tcp"));

        if (source["type"] != null && Get("type") != (string)type.SelectedItem) throw new Exception("无法编辑此协议");
        var existing = source["plugin"] as JsonObject;
        var pluginType = existing?["type"]?.ToString() ?? "";
        var custom = existing != null && pluginType is not ("https2http" or "tls2raw");
        var address = existing?["localAddr"]?.ToString();
        var split = address?.LastIndexOf(':') ?? -1;
        var host = Field(panel, "本地地址", split > 0 ? address![..split].Trim('[', ']') : Get("localIP", "127.0.0.1"));
        var local = Field(panel, "本地端口", split > 0 ? address![(split + 1)..] : Get("localPort"));
        if (custom)
        {
            host.Visibility = local.Visibility = Visibility.Collapsed;
            panel.Children.Add(Label("插件 · " + pluginType));
        }
        var remote = Field(panel, "远程端口", Get("remotePort"));
        var domains = Field(panel, "自定义域名（逗号分隔）", ListText("customDomains"));
        var subdomain = Field(panel, "子域名", Get("subdomain"));
        var paths = Field(panel, "URL 路径（逗号分隔）", ListText("locations"));
        var rewrite = Field(panel, "Host 请求头重写", Get("hostHeaderRewrite"));
        var user = Field(panel, "HTTP 用户名", Get("httpUser"));
        var password = new PasswordBox { Header = L("HTTP 密码"), Password = Get("httpPassword") };
        panel.Children.Add(password);
        var secret = new PasswordBox { Header = L("访问密钥"), Password = Get("secretKey") };
        panel.Children.Add(secret);
        var allowed = Field(panel, "允许的用户（逗号分隔）", ListText("allowUsers"));

        var pluginPanel = new StackPanel { Spacing = 8 };
        panel.Children.Add(pluginPanel);
        var plugin = PickValue(pluginPanel, "TLS 插件", ["无", "https2http", "tls2raw"], pluginType);
        var cert = Field(pluginPanel, "证书路径", existing?["crtPath"]?.ToString() ?? "");
        var key = Field(pluginPanel, "私钥路径", existing?["keyPath"]?.ToString() ?? "");
        var transport = source["transport"] as JsonObject ?? new JsonObject();
        var extra = Section(panel, "代理传输配置");
        CheckBox Flag(string title, string field)
        {
            var toggle = new CheckBox { Content = L(title), IsChecked = transport[field]?.GetValue<bool>() ?? false };
            extra.Children.Add(toggle);
            return toggle;
        }
        var encryption = Flag("传输加密", "useEncryption");
        var compression = Flag("传输压缩", "useCompression");
        var protocol = PickValue(extra, "PROXY Protocol", ["关闭", "v1", "v2"], transport["proxyProtocolVersion"]?.ToString() ?? "");
        var limit = Field(extra, "带宽限制", transport["bandwidthLimit"]?.ToString() ?? "");
        limit.PlaceholderText = "1MB / 500KB";
        var mode = PickValue(extra, "限速位置", ["client", "server"], transport["bandwidthLimitMode"]?.ToString() ?? "client");
        void Display()
        {
            var kind = (string)type.SelectedItem;
            void Show(bool visible, params FrameworkElement[] controls)
            {
                foreach (var control in controls) control.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            }
            Show(kind is "tcp" or "udp", remote);
            Show(kind is "http" or "https" or "tcpmux", domains, subdomain);
            Show(kind == "http", paths, rewrite);
            Show(kind is "http" or "tcpmux", user, password);
            Show(kind is "stcp" or "sudp" or "xtcp", secret, allowed);
            Show(!custom && (kind is "tcp" or "https"), pluginPanel);
            Show(plugin.SelectedIndex > 0, cert, key);
        }
        Display();
        type.SelectionChanged += (_, _) => Display();
        plugin.SelectionChanged += (_, _) => Display();

        return title =>
        {
            var item = source.DeepClone().AsObject();
            var kind = (string)type.SelectedItem;
            item["name"] = title;
            if (kind != Get("type", kind))
            {
                foreach (var field in new[] { "remotePort", "customDomains", "subdomain", "locations", "hostHeaderRewrite", "httpUser", "httpPassword", "multiplexer", "secretKey", "allowUsers", "requestHeaders", "responseHeaders", "routeByHTTPUser", "httpHeaderRoute", "loadBalancer", "natTraversal" })
                {
                    item.Remove(field);
                }
            }
            item["type"] = kind;
            if (!custom)
            {
                var ip = host.Text.Trim();
                if (ip == "") throw new Exception("请填写本地地址");
                var port = Port(local);
                if (pluginPanel.Visibility == Visibility.Visible && plugin.SelectedIndex > 0)
                {
                    if (string.IsNullOrWhiteSpace(cert.Text) || string.IsNullOrWhiteSpace(key.Text)) throw new Exception("请填写证书和私钥路径");
                    var config = pluginType == (string)plugin.SelectedItem ? existing!.DeepClone().AsObject() : new JsonObject();
                    config["type"] = (string)plugin.SelectedItem;
                    config["localAddr"] = ip.Contains(':') ? $"[{ip.Trim('[', ']')}]:{port}" : $"{ip}:{port}";
                    config["crtPath"] = cert.Text.Trim();
                    config["keyPath"] = key.Text.Trim();
                    item["plugin"] = config;
                    item.Remove("localIP");
                    item.Remove("localPort");
                }
                else
                {
                    item.Remove("plugin");
                    item["localIP"] = ip;
                    item["localPort"] = port;
                }
            }
            if (kind is "tcp" or "udp") item["remotePort"] = Port(remote, 0);
            if (kind is "http" or "https" or "tcpmux")
            {
                Values(item, "customDomains", domains.Text);
                Optional(item, "subdomain", subdomain.Text.Trim());
                if (item["customDomains"] == null && item["subdomain"] == null) throw new Exception("请输入自定义域名或子域名");
            }
            if (kind == "http")
            {
                Values(item, "locations", paths.Text);
                if (item["locations"] is JsonArray routes && routes.Any(x => !x!.ToString().StartsWith('/'))) throw new Exception("URL 路径应以 / 开头");
                Optional(item, "hostHeaderRewrite", rewrite.Text.Trim());
            }
            if (kind == "tcpmux") item["multiplexer"] = "httpconnect";
            if (kind is "http" or "tcpmux")
            {
                Optional(item, "httpUser", user.Text);
                Optional(item, "httpPassword", password.Password);
            }
            if (kind is "stcp" or "sudp" or "xtcp")
            {
                Optional(item, "secretKey", secret.Password);
                Values(item, "allowUsers", allowed.Text);
            }
            var settings = transport.DeepClone().AsObject();
            settings["useEncryption"] = encryption.IsChecked == true;
            settings["useCompression"] = compression.IsChecked == true;
            Optional(settings, "proxyProtocolVersion", protocol.SelectedIndex == 0 ? "" : (string)protocol.SelectedItem);
            var bandwidth = limit.Text.Trim().ToUpperInvariant();
            if (bandwidth != "" && !Regex.IsMatch(bandwidth, @"^\d+(\.\d+)?(KB|MB)$")) throw new Exception("带宽格式示例 500KB、1MB");
            Optional(settings, "bandwidthLimit", bandwidth);
            Optional(settings, "bandwidthLimitMode", bandwidth == "" ? "" : (string)mode.SelectedItem);
            item["transport"] = settings;
            return item;
        };
    }
}
