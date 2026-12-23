using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace UpdateExpress.Services;

/// <summary>
/// Runs the proxy page connection test. Manual proxy and PAC affect this test only.
/// Windows system proxy, Windows Update, and WinGet settings are not changed.
/// </summary>
internal static class ProxyConnectionTester
{
    public const string DefaultTarget = "https://www.microsoft.com/";

    internal sealed record Outcome(string Route, int StatusCode, string ReasonPhrase, bool Success, string Target);

    public static async Task<Outcome> RunAsync(
        bool manual,
        string server,
        bool pacEnabled,
        string pacUrl,
        string target = DefaultTarget,
        CancellationToken cancellationToken = default)
    {
        server = (server ?? "").Trim();
        pacUrl = (pacUrl ?? "").Trim();

        if (manual && pacEnabled)
            return await RunPacAsync(pacUrl, target, cancellationToken);

        if (manual)
        {
            if (server.Length == 0)
                return await SendAsync(useProxy: false, proxyHostPort: null, AppLanguage.T("Direct (manual)"), target, cancellationToken);
            if (!TryManualProxy(server, out var proxyUri))
                throw new ArgumentException(AppLanguage.T("Enter a valid proxy as host:port."));
            return await SendAsync(useProxy: true, proxyUri.Host + ":" + proxyUri.Port, AppLanguage.Tf("Manual proxy {0}", server), target, cancellationToken);
        }

        return await SendAsync(useProxy: true, proxyHostPort: null, AppLanguage.T("Windows current user proxy (system resolver)"), target, cancellationToken, useSystemProxy: true);
    }

    internal static bool TryManualProxy(string server, out Uri proxyUri)
    {
        proxyUri = null!;
        return Uri.TryCreate("http://" + server, UriKind.Absolute, out proxyUri!)
            && proxyUri.Port >= 1 && proxyUri.Port <= 65535
            && proxyUri.Host.Length > 0
            && !server.Contains('/');
    }

    private static async Task<Outcome> RunPacAsync(string pacUrl, string target, CancellationToken cancellationToken)
    {
        if (!PacProxyResolver.IsValidPacUrl(pacUrl))
            throw new ArgumentException(AppLanguage.T("Enter a valid HTTP or HTTPS PAC URL."));

        var hops = await PacProxyResolver.ResolveAsync(pacUrl, target, cancellationToken);
        Exception? last = null;
        bool sawSocks = false;
        foreach (var hop in hops)
        {
            if (hop.Socks)
            {
                sawSocks = true;
                continue;
            }
            try
            {
                string route = hop.Direct
                    ? AppLanguage.Tf("PAC {0} via DIRECT", pacUrl)
                    : AppLanguage.Tf("PAC {0} via {1}", pacUrl, hop.HostPort ?? "");
                return await SendAsync(!hop.Direct, hop.HostPort, route, target, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested) throw;
                last = ex;
            }
        }

        if (last != null) throw last;
        if (sawSocks)
            throw new InvalidOperationException(AppLanguage.T("SOCKS proxies from PAC are not supported by this connection test."));
        throw new InvalidOperationException(AppLanguage.T("PAC script returned no usable proxy."));
    }

    private static async Task<Outcome> SendAsync(
        bool useProxy,
        string? proxyHostPort,
        string route,
        string target,
        CancellationToken cancellationToken,
        bool useSystemProxy = false)
    {
        using var handler = new HttpClientHandler();
        if (useSystemProxy)
        {
            handler.UseProxy = true;
        }
        else if (!useProxy)
        {
            handler.UseProxy = false;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(proxyHostPort) || !Uri.TryCreate("http://" + proxyHostPort, UriKind.Absolute, out var proxyUri))
                throw new ArgumentException(AppLanguage.T("Enter a valid proxy as host:port."));
            handler.UseProxy = true;
            handler.Proxy = new WebProxy(proxyUri);
        }

        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        using var response = await client.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        return new Outcome(route, (int)response.StatusCode, response.ReasonPhrase ?? "", response.IsSuccessStatusCode, target);
    }
}
