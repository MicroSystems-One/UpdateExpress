using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Win32;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

[CollectionDefinition("PacProxy", DisableParallelization = true)]
public class PacProxyCollection
{
}

[Collection("PacProxy")]
public class PacProxyResolverTests
{
    [Fact]
    public void Parser_accepts_winhttp_and_pac_proxy_lists()
    {
        var direct = PacProxyResolver.ParseProxyList(null, namedProxy: false);
        Assert.Single(direct);
        Assert.True(direct[0].Direct);

        var named = PacProxyResolver.ParseProxyList("kunde.proxy.nhn.no:8080", namedProxy: true);
        Assert.Single(named);
        Assert.False(named[0].Direct);
        Assert.Equal("kunde.proxy.nhn.no:8080", named[0].HostPort);

        var pac = PacProxyResolver.ParseProxyList("PROXY first.example:8080; PROXY second.example:8081; DIRECT", namedProxy: true);
        Assert.Equal(3, pac.Count);
        Assert.Equal("first.example:8080", pac[0].HostPort);
        Assert.Equal("second.example:8081", pac[1].HostPort);
        Assert.True(pac[2].Direct);

        var socks = PacProxyResolver.ParseProxyList("SOCKS socks.example:1080", namedProxy: true);
        Assert.Single(socks);
        Assert.True(socks[0].Socks);
        Assert.Equal("socks.example:1080", socks[0].HostPort);
    }

    [Fact]
    public void Pac_url_must_be_http_or_https()
    {
        Assert.True(PacProxyResolver.IsValidPacUrl("http://config.nhn.no/kunde.pac"));
        Assert.True(PacProxyResolver.IsValidPacUrl("https://config.nhn.no/kunde.pac"));
        Assert.False(PacProxyResolver.IsValidPacUrl("file:///C:/proxy.pac"));
        Assert.False(PacProxyResolver.IsValidPacUrl("kunde.pac"));
        Assert.False(PacProxyResolver.IsValidPacUrl(""));
    }

    [Fact]
    public void Norwegian_copy_covers_pac_execution()
    {
        Assert.Equal(
            "Den lagrede profilen gjelder bare denne appens tilkoblingstest. Testresultatet er ikke en vurdering av Windows Update eller WinGet. Lagring endrer ikke Windows, Windows Update, WinGet eller systemproxyen. Når PAC er aktivert, laster tilkoblingstesten ned PAC-skriptet og kjører det.",
            UiStrings.Norwegian["The saved profile is only for this app's connection test. The test result is not a verdict for Windows Update or WinGet. Saving does not change Windows, Windows Update, WinGet, or the system proxy. When PAC is enabled, the connection test downloads and runs the PAC script."]);
        Assert.Equal(
            "Proxy-profil lagret. Den lagrede profilen gjelder bare denne appens tilkoblingstest. Windows, Windows Update, WinGet og systemproxyen ble ikke endret.",
            UiStrings.Norwegian["Proxy profile saved. The saved profile is only for this app's connection test. Windows, Windows Update, WinGet, and the system proxy were not changed."]);
        Assert.Contains("not a verdict for Windows Update or WinGet", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "ProxySettingsView.cs")));
        Assert.Equal("Kunne ikke kjøre PAC-skript: ", UiStrings.Norwegian["Unable to run PAC script: "]);
        Assert.Equal("PAC-skriptet kunne ikke lastes ned.", UiStrings.Norwegian["The PAC script could not be downloaded."]);
        Assert.DoesNotContain(
            "PAC test unavailable",
            File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "ProxySettingsView.cs")));
        Assert.Contains("ProxyConnectionTester.RunAsync", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "ProxySettingsView.cs")));
    }

    [Fact]
    public async Task WinHttp_runs_a_local_pac_script_and_leaves_windows_proxy_unchanged()
    {
        var before = ReadWindowsProxy();
        await using var pac = LocalPacServer.Start("function FindProxyForURL(url, host) { return \"PROXY 127.0.0.1:18080\"; }");
        var hops = await PacProxyResolver.ResolveAsync(pac.Url, "http://example.com/");
        Assert.True(hops.Any(hop => !hop.Direct && hop.HostPort == "127.0.0.1:18080"), string.Join(", ", hops.Select(h => h.Direct ? "DIRECT" : h.HostPort)));
        Assert.Equal(before, ReadWindowsProxy());
    }

    [Fact]
    public async Task Connection_test_uses_pac_direct_result()
    {
        var before = ReadWindowsProxy();
        await using var target = LocalHttpServer.Start("pac-ok");
        await using var pac = LocalPacServer.Start("function FindProxyForURL(url, host) { return \"DIRECT\"; }");
        var result = await ProxyConnectionTester.RunAsync(
            manual: true,
            server: "kunde.proxy.nhn.no:8080",
            pacEnabled: true,
            pacUrl: pac.Url,
            target: target.Url);
        Assert.True(result.Success);
        Assert.Equal(200, result.StatusCode);
        Assert.Contains("DIRECT", result.Route);
        Assert.Contains(pac.Url, result.Route);
        Assert.Equal(before, ReadWindowsProxy());
    }

    [Fact]
    public async Task Connection_test_uses_pac_proxy_result()
    {
        var before = ReadWindowsProxy();
        string host = LocalNonLoopbackIPv4();
        await using var target = LocalHttpServer.Start("via-proxy", host);
        await using var proxy = LocalHttpProxy.Start();
        await using var pac = LocalPacServer.Start("function FindProxyForURL(url, host) { return \"PROXY 127.0.0.1:" + proxy.Port + "\"; }");
        var hops = await PacProxyResolver.ResolveAsync(pac.Url, target.Url);
        var result = await ProxyConnectionTester.RunAsync(
            manual: true,
            server: "",
            pacEnabled: true,
            pacUrl: pac.Url,
            target: target.Url);
        Assert.True(result.Success, result.Route + " status=" + result.StatusCode + " localHops=" + string.Join(",", hops.Select(h => h.Direct ? "DIRECT" : h.HostPort)));
        Assert.Equal(200, result.StatusCode);
        Assert.True(result.Route.Contains("127.0.0.1:" + proxy.Port, StringComparison.Ordinal), result.Route + " requests=" + proxy.Requests);
        Assert.True(proxy.Requests > 0, result.Route);
        Assert.Equal(before, ReadWindowsProxy());
    }

    [Fact]
    public async Task Unreachable_pac_url_fails_the_connection_test()
    {
        var before = ReadWindowsProxy();
        var error = await Assert.ThrowsAnyAsync<Exception>(() => ProxyConnectionTester.RunAsync(
            manual: true,
            server: "",
            pacEnabled: true,
            pacUrl: "http://127.0.0.1:1/missing.pac",
            target: "http://example.com/"));
        Assert.Contains("PAC", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(
            error.Message.Contains(AppLanguage.T("The PAC script could not be downloaded."), StringComparison.Ordinal)
            || error.Message.Contains(AppLanguage.T("The PAC script host could not be reached."), StringComparison.Ordinal)
            || error.Message.Contains(AppLanguage.T("The PAC script request timed out."), StringComparison.Ordinal)
            || error.Message.Contains("PAC", StringComparison.OrdinalIgnoreCase),
            error.Message);
        Assert.Equal(before, ReadWindowsProxy());
    }

    [Fact]
    public async Task Manual_direct_connection_test_still_works_when_pac_is_off()
    {
        await using var target = LocalHttpServer.Start("direct-ok");
        var result = await ProxyConnectionTester.RunAsync(
            manual: true,
            server: "",
            pacEnabled: false,
            pacUrl: "",
            target: target.Url);
        Assert.True(result.Success);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal(AppLanguage.T("Direct (manual)"), result.Route);
    }

    private static string LocalNonLoopbackIPv4()
    {
        foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
            foreach (var address in nic.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address.Address))
                    return address.Address.ToString();
            }
        }
        throw new InvalidOperationException("No non-loopback IPv4 address is available for the local PAC proxy test.");
    }

    private static (int Enable, string? Server, string? Pac, int AutoDetect) ReadWindowsProxy()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
        return (
            Convert.ToInt32(key?.GetValue("ProxyEnable", 0) ?? 0),
            key?.GetValue("ProxyServer") as string,
            key?.GetValue("AutoConfigURL") as string,
            Convert.ToInt32(key?.GetValue("AutoDetect", 0) ?? 0));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }

    private sealed class LocalPacServer : IAsyncDisposable
    {
        private readonly HttpListener _listener;
        private readonly CancellationTokenSource _stop;
        private readonly Task _loop;
        public string Url { get; }

        private LocalPacServer(HttpListener listener, string url, CancellationTokenSource stop, Task loop)
        {
            _listener = listener;
            Url = url;
            _stop = stop;
            _loop = loop;
        }

        public static LocalPacServer Start(string script)
        {
            int port = FreePort();
            string prefix = "http://127.0.0.1:" + port + "/";
            var listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            listener.Start();
            var stop = new CancellationTokenSource();
            var loop = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    HttpListenerContext context;
                    try { context = await listener.GetContextAsync(); }
                    catch (Exception) when (stop.IsCancellationRequested || !listener.IsListening) { break; }
                    byte[] body = Encoding.ASCII.GetBytes(script);
                    context.Response.StatusCode = 200;
                    context.Response.ContentType = "application/x-ns-proxy-autoconfig";
                    context.Response.ContentLength64 = body.Length;
                    await context.Response.OutputStream.WriteAsync(body);
                    context.Response.Close();
                }
            });
            return new LocalPacServer(listener, prefix + "proxy.pac", stop, loop);
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            try { _listener.Stop(); } catch { }
            try { await _loop; } catch { }
            _listener.Close();
            _stop.Dispose();
        }
    }

    private sealed class LocalHttpServer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _stop;
        private readonly Task _loop;
        public string Url { get; }

        private LocalHttpServer(TcpListener listener, string url, CancellationTokenSource stop, Task loop)
        {
            _listener = listener;
            Url = url;
            _stop = stop;
            _loop = loop;
        }

        public static LocalHttpServer Start(string bodyText, string host = "127.0.0.1")
        {
            var listener = new TcpListener(IPAddress.Any, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var stop = new CancellationTokenSource();
            var loop = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    TcpClient client;
                    try { client = await listener.AcceptTcpClientAsync(stop.Token); }
                    catch (Exception) when (stop.IsCancellationRequested) { break; }
                    _ = Task.Run(() => ServeAsync(client, bodyText, stop.Token));
                }
            });
            return new LocalHttpServer(listener, "http://" + host + ":" + port + "/", stop, loop);
        }

        private static async Task ServeAsync(TcpClient client, string bodyText, CancellationToken token)
        {
            using (client)
            using (var stream = client.GetStream())
            {
                var buffer = new byte[4096];
                var received = new MemoryStream();
                while (received.Length < 65536)
                {
                    int read = await stream.ReadAsync(buffer, token);
                    if (read <= 0) return;
                    received.Write(buffer, 0, read);
                    if (Encoding.ASCII.GetString(received.ToArray()).Contains("\r\n\r\n")) break;
                }
                byte[] body = Encoding.ASCII.GetBytes(bodyText);
                string header = "HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
                byte[] headerBytes = Encoding.ASCII.GetBytes(header);
                await stream.WriteAsync(headerBytes, token);
                await stream.WriteAsync(body, token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            try { _listener.Stop(); } catch { }
            try { await _loop; } catch { }
            _stop.Dispose();
        }
    }

    private sealed class LocalHttpProxy : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _stop;
        private readonly Task _loop;
        public int Port { get; }
        public int Requests => _requests;
        private int _requests;

        private LocalHttpProxy(TcpListener listener, int port, CancellationTokenSource stop, Task loop)
        {
            _listener = listener;
            Port = port;
            _stop = stop;
            _loop = loop;
        }

        public static LocalHttpProxy Start()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var stop = new CancellationTokenSource();
            LocalHttpProxy? proxy = null;
            var loop = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    TcpClient client;
                    try { client = await listener.AcceptTcpClientAsync(stop.Token); }
                    catch (Exception) when (stop.IsCancellationRequested) { break; }
                    _ = Task.Run(() => HandleAsync(client, proxy!, stop.Token));
                }
            });
            proxy = new LocalHttpProxy(listener, port, stop, loop);
            return proxy;
        }

        private static async Task HandleAsync(TcpClient client, LocalHttpProxy proxy, CancellationToken token)
        {
            using (client)
            using (var stream = client.GetStream())
            {
                var buffer = new byte[8192];
                var received = new MemoryStream();
                while (received.Length < 65536)
                {
                    int read = await stream.ReadAsync(buffer, token);
                    if (read <= 0) return;
                    received.Write(buffer, 0, read);
                    string soFar = Encoding.ASCII.GetString(received.ToArray());
                    if (soFar.Contains("\r\n\r\n")) break;
                }
                string request = Encoding.ASCII.GetString(received.ToArray());
                Interlocked.Increment(ref proxy._requests);
                string first = request.Split('\n')[0].Trim();
                string[] parts = first.Split(' ');
                if (parts.Length < 2) return;
                if (parts[0].Equals("CONNECT", StringComparison.OrdinalIgnoreCase))
                {
                    string[] hostPort = parts[1].Split(':');
                    string host = hostPort[0];
                    int port = hostPort.Length > 1 && int.TryParse(hostPort[1], out int parsed) ? parsed : 443;
                    using var tunnel = new TcpClient();
                    await tunnel.ConnectAsync(host, port, token);
                    using var remote = tunnel.GetStream();
                    byte[] established = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                    await stream.WriteAsync(established, token);
                    var upCopy = remote.CopyToAsync(stream, token);
                    var downCopy = stream.CopyToAsync(remote, token);
                    await Task.WhenAny(upCopy, downCopy);
                    return;
                }
                if (!Uri.TryCreate(parts[1], UriKind.Absolute, out var target)) return;
                using var upstream = new TcpClient();
                await upstream.ConnectAsync(target.Host, target.Port, token);
                using var up = upstream.GetStream();
                string path = string.IsNullOrEmpty(target.PathAndQuery) ? "/" : target.PathAndQuery;
                string forward = parts[0] + " " + path + " HTTP/1.1\r\nHost: " + target.Host + ":" + target.Port + "\r\nConnection: close\r\n\r\n";
                byte[] forwardBytes = Encoding.ASCII.GetBytes(forward);
                await up.WriteAsync(forwardBytes, token);
                var copy = new byte[8192];
                int n;
                while ((n = await up.ReadAsync(copy, token)) > 0)
                    await stream.WriteAsync(copy.AsMemory(0, n), token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            try { _listener.Stop(); } catch { }
            try { await _loop; } catch { }
            _stop.Dispose();
        }
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
