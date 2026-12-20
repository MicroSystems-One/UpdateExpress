using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UpdateExpress.Services;

/// <summary>Public WAN address and the ISP that announces it.</summary>
internal readonly record struct WanIdentity(string? Ip, string? Provider);

/// <summary>
/// Public WAN address for the speed and stability windows.
/// Cloudflare trace (then ipify) supplies the IP. The same body is checked for a
/// provider; Cloudflare does not return one, so IPinfo is queried for the ISP.
/// </summary>
internal static class WanIpLookup
{
    internal const string CloudflareTraceUrl = NetworkSpeedTest.LatencyUrl;
    internal const string FallbackUrl = "https://api.ipify.org";
    internal const string ProviderUrlFormat = "https://ipinfo.io/{0}/json";
    internal const string ProviderOrgUrlFormat = "https://ipinfo.io/{0}/org";

    private static readonly Regex AsnPrefix = new(@"^AS\d+\s+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static async Task<WanIdentity> LookupAsync(CancellationToken cancellationToken)
    {
        string? ip = null;
        string? provider = null;

        foreach (string url in new[] { CloudflareTraceUrl, FallbackUrl })
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                string body = await ReadBodyAsync(url, cancellationToken).ConfigureAwait(false);
                ip ??= Parse(body);
                provider ??= ParseProvider(body);
                if (!string.IsNullOrWhiteSpace(ip))
                    break;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Try the next public endpoint.
            }
        }

        if (!string.IsNullOrWhiteSpace(ip) && string.IsNullOrWhiteSpace(provider))
            provider = await LookupProviderAsync(ip, cancellationToken).ConfigureAwait(false);

        return new WanIdentity(ip, provider);
    }

    internal static string? Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        foreach (string raw in body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = raw.Trim();
            if (line.StartsWith("ip=", StringComparison.OrdinalIgnoreCase))
                line = line[3..].Trim();
            if (TryNormalize(line, out string? ip))
                return ip;
        }

        return ParseJsonIp(body);
    }

    internal static string? ParseProvider(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        foreach (string raw in body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = raw.Trim();
            foreach (string prefix in new[] { "isp=", "org=", "provider=" })
            {
                if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    string? named = CleanProvider(line[prefix.Length..]);
                    if (named is not null) return named;
                }
            }
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (string name in new[] { "isp", "org", "provider", "as_name", "asn_org" })
                {
                    if (doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                    {
                        string? named = CleanProvider(value.GetString());
                        if (named is not null) return named;
                    }
                }
                // A JSON object is not itself a provider name, even when org/isp is empty.
                return null;
            }
        }
        catch (JsonException)
        {
            // Plain-text org replies are handled below.
        }

        string plain = body.Trim();
        if (plain.Contains('\n') || TryNormalize(plain, out _))
            return null;
        return CleanProvider(plain);
    }

    internal static string FormatLine(WanIdentity identity, bool norwegian)
    {
        string wan = Labeled("WAN IP", identity.Ip, norwegian);
        string isp = Labeled("Internet provider", identity.Provider, norwegian);
        return wan + Environment.NewLine + isp;
    }

    internal static string FormatLine(string? ip, bool norwegian) =>
        FormatLine(new WanIdentity(ip, null), norwegian);

    private static string Labeled(string key, string? value, bool norwegian)
    {
        string label = AppLanguage.ForLanguage(key, norwegian ? "no" : "en");
        string shown = string.IsNullOrWhiteSpace(value)
            ? AppLanguage.ForLanguage("Unavailable", norwegian ? "no" : "en")
            : value;
        return label + ": " + shown;
    }

    private static async Task<string?> LookupProviderAsync(string ip, CancellationToken cancellationToken)
    {
        string escaped = Uri.EscapeDataString(ip);
        foreach (string format in new[] { ProviderUrlFormat, ProviderOrgUrlFormat })
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                string url = string.Format(System.Globalization.CultureInfo.InvariantCulture, format, escaped);
                string body = await ReadBodyAsync(url, cancellationToken, browserHeaders: false).ConfigureAwait(false);
                string? provider = ParseProvider(body);
                if (!string.IsNullOrWhiteSpace(provider))
                    return provider;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Try the plain-text org endpoint next.
            }
        }
        return null;
    }

    private static async Task<string> ReadBodyAsync(string url, CancellationToken cancellationToken, bool browserHeaders = true)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        if (browserHeaders)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", NetworkSpeedTest.BrowserUserAgent);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
        }
        using var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string? ParseJsonIp(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("ip", out var value)
                && value.ValueKind == JsonValueKind.String
                && TryNormalize(value.GetString() ?? "", out string? ip))
                return ip;
        }
        catch (JsonException)
        {
            return null;
        }
        return null;
    }

    private static string? CleanProvider(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        string trimmed = AsnPrefix.Replace(value.Trim(), "");
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static bool TryNormalize(string text, out string? ip)
    {
        ip = null;
        if (!IPAddress.TryParse(text, out var address))
            return false;
        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal)
            return false;
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            byte[] v6 = address.GetAddressBytes();
            if ((v6[0] & 0xFE) == 0xFC) return false;
        }
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] bytes = address.GetAddressBytes();
            if (bytes[0] == 10) return false;
            if (bytes[0] == 192 && bytes[1] == 168) return false;
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return false;
            if (bytes[0] == 169 && bytes[1] == 254) return false;
        }
        ip = address.ToString();
        return true;
    }
}
