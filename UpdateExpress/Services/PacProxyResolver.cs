using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace UpdateExpress.Services;

/// <summary>
/// Downloads and runs a PAC script for the app connection test.
/// Uses WinHTTP with an explicit PAC URL and never writes Windows proxy settings.
/// </summary>
internal static class PacProxyResolver
{
    internal const uint AccessTypeNoProxy = 1;
    internal const uint AccessTypeNamedProxy = 3;
    private const uint AutoProxyConfigUrl = 0x00000002;
    private const int TimeoutMs = 10000;

    internal sealed record Hop(bool Direct, string? HostPort, bool Socks);

    public static bool IsValidPacUrl(string? pacUrl) =>
        Uri.TryCreate(pacUrl, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && !string.IsNullOrWhiteSpace(uri.Host);

    public static Task<IReadOnlyList<Hop>> ResolveAsync(string pacUrl, string targetUrl, CancellationToken cancellationToken = default) =>
        Task.Run(() => Resolve(pacUrl, targetUrl), cancellationToken);

    public static IReadOnlyList<Hop> Resolve(string pacUrl, string targetUrl)
    {
        if (!IsValidPacUrl(pacUrl))
            throw new ArgumentException(AppLanguage.T("Enter a valid HTTP or HTTPS PAC URL."));
        if (!Uri.TryCreate(targetUrl, UriKind.Absolute, out _))
            throw new ArgumentException(targetUrl);

        IntPtr session = IntPtr.Zero;
        var info = new WinHttpProxyInfo();
        try
        {
            session = WinHttpOpen("UpdateExpress-PAC", AccessTypeNoProxy, null, null, 0);
            if (session == IntPtr.Zero)
                throw PacFailure(Marshal.GetLastWin32Error());
            WinHttpSetTimeouts(session, TimeoutMs, TimeoutMs, TimeoutMs, TimeoutMs);

            var options = new WinHttpAutoProxyOptions
            {
                Flags = AutoProxyConfigUrl,
                AutoConfigUrl = pacUrl,
                AutoLogonIfChallenged = true
            };
            if (!WinHttpGetProxyForUrl(session, targetUrl, ref options, out info))
                throw PacFailure(Marshal.GetLastWin32Error());

            string? proxyList = info.Proxy == IntPtr.Zero ? null : Marshal.PtrToStringUni(info.Proxy);
            bool namedProxy = info.AccessType == AccessTypeNamedProxy;
            var hops = ParseProxyList(proxyList, namedProxy);
            if (hops.Count == 0)
                throw new InvalidOperationException(AppLanguage.T("PAC script returned no usable proxy."));
            return hops;
        }
        finally
        {
            if (info.Proxy != IntPtr.Zero) GlobalFree(info.Proxy);
            if (info.ProxyBypass != IntPtr.Zero) GlobalFree(info.ProxyBypass);
            if (session != IntPtr.Zero) WinHttpCloseHandle(session);
        }
    }

    internal static IReadOnlyList<Hop> ParseProxyList(string? proxyList, bool namedProxy)
    {
        if (!namedProxy || string.IsNullOrWhiteSpace(proxyList))
            return new[] { new Hop(true, null, false) };

        var hops = new List<Hop>();
        foreach (string raw in proxyList.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string token = raw.Trim();
            if (token.Length == 0) continue;
            if (token.Equals("DIRECT", StringComparison.OrdinalIgnoreCase))
            {
                hops.Add(new Hop(true, null, false));
                continue;
            }

            bool socks = false;
            string endpoint = token;
            int eq = token.IndexOf('=');
            if (eq > 0)
            {
                string kind = token[..eq];
                endpoint = token[(eq + 1)..];
                socks = kind.StartsWith("socks", StringComparison.OrdinalIgnoreCase);
            }
            else if (token.StartsWith("PROXY ", StringComparison.OrdinalIgnoreCase)
                || token.StartsWith("HTTP ", StringComparison.OrdinalIgnoreCase)
                || token.StartsWith("HTTPS ", StringComparison.OrdinalIgnoreCase))
            {
                endpoint = token[(token.IndexOf(' ') + 1)..].Trim();
            }
            else if (token.StartsWith("SOCKS", StringComparison.OrdinalIgnoreCase))
            {
                socks = true;
                int space = token.IndexOf(' ');
                endpoint = space > 0 ? token[(space + 1)..].Trim() : "";
            }

            if (endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                endpoint = endpoint["http://".Length..];
            else if (endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                endpoint = endpoint["https://".Length..];

            foreach (string part in endpoint.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Equals("DIRECT", StringComparison.OrdinalIgnoreCase))
                {
                    hops.Add(new Hop(true, null, false));
                    continue;
                }
                if (!TryNormalizeHostPort(part, out string hostPort))
                    continue;
                hops.Add(new Hop(false, hostPort, socks));
            }
        }
        return hops;
    }

    internal static bool TryNormalizeHostPort(string endpoint, out string hostPort)
    {
        hostPort = "";
        if (string.IsNullOrWhiteSpace(endpoint) || endpoint.Contains('/')) return false;
        string value = endpoint.Trim();
        if (!value.Contains(':')) value += ":80";
        if (!Uri.TryCreate("http://" + value, UriKind.Absolute, out var uri)) return false;
        if (uri.Port < 1 || uri.Port > 65535 || string.IsNullOrWhiteSpace(uri.Host)) return false;
        hostPort = uri.Host + ":" + uri.Port;
        return true;
    }

    private static Exception PacFailure(int error)
    {
        string detail = error switch
        {
            12167 => AppLanguage.T("The PAC script could not be downloaded."),
            12166 => AppLanguage.T("The PAC script is invalid."),
            12002 => AppLanguage.T("The PAC script request timed out."),
            12007 => AppLanguage.T("The PAC script host name could not be resolved."),
            12029 => AppLanguage.T("The PAC script host could not be reached."),
            0 => AppLanguage.T("PAC script could not be executed."),
            _ => new Win32Exception(error).Message
        };
        return new InvalidOperationException(AppLanguage.T("Unable to run PAC script: ") + detail);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinHttpAutoProxyOptions
    {
        public uint Flags;
        public uint AutoDetectFlags;
        public string? AutoConfigUrl;
        public IntPtr Reserved;
        public uint ReservedFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool AutoLogonIfChallenged;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinHttpProxyInfo
    {
        public uint AccessType;
        public IntPtr Proxy;
        public IntPtr ProxyBypass;
    }

    [DllImport("winhttp.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr WinHttpOpen(string? userAgent, uint accessType, string? proxy, string? proxyBypass, uint flags);

    [DllImport("winhttp.dll", SetLastError = true)]
    private static extern bool WinHttpSetTimeouts(IntPtr session, int resolveTimeout, int connectTimeout, int sendTimeout, int receiveTimeout);

    [DllImport("winhttp.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool WinHttpGetProxyForUrl(IntPtr session, string url, ref WinHttpAutoProxyOptions autoProxyOptions, out WinHttpProxyInfo proxyInfo);

    [DllImport("winhttp.dll", SetLastError = true)]
    private static extern bool WinHttpCloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr handle);
}
