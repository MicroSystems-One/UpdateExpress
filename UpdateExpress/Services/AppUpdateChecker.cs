using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace UpdateExpress.Services;

internal enum AppUpdateStatus
{
    UpToDate,
    UpdateAvailable,
    CheckFailed
}

internal sealed class AppUpdateManifest
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    [JsonPropertyName("publishedAt")]
    public string PublishedAt { get; set; } = "";

    [JsonPropertyName("releaseNotes")]
    public string ReleaseNotes { get; set; } = "";

    [JsonPropertyName("downloadUrl")]
    public string DownloadUrl { get; set; } = "";

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = "";
}

internal sealed class AppUpdateCheckResult
{
    public AppUpdateStatus Status { get; init; }
    public string InstalledVersion { get; init; } = ProductVersion.Display;
    public string? AvailableVersion { get; init; }
    public string? ReleaseNotes { get; init; }
    public string? DownloadUrl { get; init; }
    public string? Sha256 { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// Reads the public UpdateExpress channel on MicroSystems-One.
/// Phase 1 checks versions; Phase 2a uses the same metadata for verified installation.
/// The mutable <c>main</c> raw URL is CDN-cached for five minutes, so a check first
/// resolves the current <c>main</c> commit and then reads <c>latest.json</c> at that SHA.
/// </summary>
internal static class AppUpdateChecker
{
    internal const string LatestJsonUrl =
        "https://raw.githubusercontent.com/MicroSystems-One/UpdateExpress/main/latest.json";

    internal const string ChannelGitRefsUrl =
        "https://github.com/MicroSystems-One/UpdateExpress.git/info/refs?service=git-upload-pack";

    internal const string ChannelRefApiUrl =
        "https://api.github.com/repos/MicroSystems-One/UpdateExpress/git/ref/heads/main";

    internal const string RawCommitUrlPrefix =
        "https://raw.githubusercontent.com/MicroSystems-One/UpdateExpress/";

    private static readonly HttpClient Http = CreateClient(handler: null);
    private static readonly Regex MainRefSha = new(
        @"([0-9a-f]{40}) refs/heads/main(?:\0|\s|$)",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Test seam. Production leaves this null and uses the shared client.</summary>
    internal static HttpMessageHandler? HandlerOverride { get; set; }

    private static HttpClient CreateClient(HttpMessageHandler? handler)
    {
        var client = handler is null
            ? new HttpClient { Timeout = TimeSpan.FromSeconds(15) }
            : new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("UpdateExpress/" + ProductVersion.Display);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    internal static string CommitLatestJsonUrl(string sha) =>
        RawCommitUrlPrefix + sha + "/latest.json";

    internal static async Task<AppUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        string installed = ProductVersion.Display;
        HttpClient? owned = null;
        try
        {
            HttpClient http = Http;
            if (HandlerOverride is not null)
            {
                owned = CreateClient(HandlerOverride);
                http = owned;
            }

            ChannelManifestFetch fetch = await FetchManifestJsonAsync(http, cancellationToken).ConfigureAwait(false);
            if (!fetch.Ok || fetch.Body is null)
                return Failed(installed, fetch.Error ?? "Update channel could not be read.");

            var manifest = JsonSerializer.Deserialize<AppUpdateManifest>(fetch.Body);
            if (manifest is null || string.IsNullOrWhiteSpace(manifest.Version))
                return Failed(installed, "Update channel returned invalid JSON (missing version).");

            string? sha256 = string.IsNullOrWhiteSpace(manifest.Sha256) ? null : manifest.Sha256.Trim();
            int comparison = CompareVersions(manifest.Version.Trim(), installed);
            if (comparison > 0)
            {
                return new AppUpdateCheckResult
                {
                    Status = AppUpdateStatus.UpdateAvailable,
                    InstalledVersion = installed,
                    AvailableVersion = manifest.Version.Trim(),
                    ReleaseNotes = string.IsNullOrWhiteSpace(manifest.ReleaseNotes) ? null : manifest.ReleaseNotes.Trim(),
                    DownloadUrl = NormalizeHttpsUrl(manifest.DownloadUrl),
                    Sha256 = sha256
                };
            }

            // A cached main/latest.json body can still be the previous channel file.
            // Reporting UpToDate from that fallback would hide a newly published release.
            if (!fetch.Fresh)
            {
                return Failed(
                    installed,
                    "Could not read a fresh update channel (" + (fetch.Error ?? "commit-specific fetch failed") +
                    "). The cached channel lists " + manifest.Version.Trim() +
                    ", which is not newer than " + installed +
                    ", so this check cannot confirm that Update Express is up to date.");
            }

            return new AppUpdateCheckResult
            {
                Status = AppUpdateStatus.UpToDate,
                InstalledVersion = installed,
                AvailableVersion = manifest.Version.Trim(),
                ReleaseNotes = string.IsNullOrWhiteSpace(manifest.ReleaseNotes) ? null : manifest.ReleaseNotes.Trim(),
                DownloadUrl = NormalizeHttpsUrl(manifest.DownloadUrl),
                Sha256 = sha256
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failed(installed, ex.Message);
        }
        finally
        {
            owned?.Dispose();
        }
    }

    internal static bool TryOpenDownload(string? downloadUrl, out string? error)
    {
        error = null;
        string? url = NormalizeHttpsUrl(downloadUrl);
        if (url is null)
        {
            error = "No HTTPS download URL was provided by the update channel.";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Resolves <c>main</c> without a GitHub token, then reads latest.json at that commit.
    /// Git smart HTTP is uncached and does not consume the unauthenticated REST rate limit.
    /// The REST ref API is a second resolver. The mutable branch raw URL is last and is
    /// marked not fresh.
    /// </summary>
    internal static async Task<ChannelManifestFetch> FetchManifestJsonAsync(
        HttpClient http,
        CancellationToken cancellationToken = default)
    {
        string? freshError = null;

        var git = await TryGetStringAsync(http, ChannelGitRefsUrl, accept: "*/*", cancellationToken).ConfigureAwait(false);
        if (git.Ok && TryParseMainShaFromGitAdvertisement(git.Body, out string gitSha))
        {
            var pinned = await TryGetStringAsync(http, CommitLatestJsonUrl(gitSha), accept: "application/json", cancellationToken)
                .ConfigureAwait(false);
            if (pinned.Ok)
                return ChannelManifestFetch.FreshBody(pinned.Body!);
            freshError = "Commit " + gitSha + " latest.json: " + pinned.Error;
        }
        else
        {
            freshError = git.Ok
                ? "Git refs advertisement did not include refs/heads/main."
                : "Git refs: " + git.Error;
        }

        var api = await TryGetStringAsync(
                http,
                ChannelRefApiUrl,
                accept: "application/vnd.github+json",
                cancellationToken)
            .ConfigureAwait(false);
        if (api.Ok && TryParseMainShaFromRefApi(api.Body, out string apiSha))
        {
            var pinned = await TryGetStringAsync(http, CommitLatestJsonUrl(apiSha), accept: "application/json", cancellationToken)
                .ConfigureAwait(false);
            if (pinned.Ok)
                return ChannelManifestFetch.FreshBody(pinned.Body!);
            freshError = AppendError(freshError, "Commit " + apiSha + " latest.json: " + pinned.Error);
        }
        else
        {
            freshError = AppendError(
                freshError,
                api.Ok ? "GitHub ref API did not return a main commit SHA." : "GitHub ref API: " + api.Error);
        }

        var cached = await TryGetStringAsync(http, LatestJsonUrl, accept: "application/json", cancellationToken)
            .ConfigureAwait(false);
        if (cached.Ok)
            return ChannelManifestFetch.CachedBody(cached.Body!, freshError);

        return ChannelManifestFetch.Failed(AppendError(freshError, "Cached channel: " + cached.Error));
    }

    internal static bool TryParseMainShaFromGitAdvertisement(string? body, out string sha)
    {
        sha = "";
        if (string.IsNullOrEmpty(body)) return false;
        Match match = MainRefSha.Match(body);
        if (!match.Success) return false;
        sha = match.Groups[1].Value;
        return IsCommitSha(sha);
    }

    internal static bool TryParseMainShaFromRefApi(string? body, out string sha)
    {
        sha = "";
        if (string.IsNullOrWhiteSpace(body)) return false;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("object", out var obj)) return false;
            if (!obj.TryGetProperty("sha", out var shaProp)) return false;
            string? value = shaProp.GetString();
            if (!IsCommitSha(value)) return false;
            sha = value!;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal static bool IsCommitSha(string? value)
    {
        if (value is null || value.Length != 40) return false;
        foreach (char c in value)
        {
            bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!hex) return false;
        }
        return true;
    }

    private static async Task<(bool Ok, string? Body, string? Error)> TryGetStringAsync(
        HttpClient http,
        string url,
        string accept,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.Clear();
            request.Headers.TryAddWithoutValidation("Accept", accept);
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (false, body, $"HTTP {(int)response.StatusCode}: {Trim(body)}");
            return (true, body, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    private static string AppendError(string? existing, string next)
    {
        if (string.IsNullOrWhiteSpace(existing)) return next;
        return existing + "; " + next;
    }

    private static AppUpdateCheckResult Failed(string installed, string error) => new()
    {
        Status = AppUpdateStatus.CheckFailed,
        InstalledVersion = installed,
        Error = error
    };

    private static string? NormalizeHttpsUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)) return null;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return null;
        return uri.AbsoluteUri;
    }

    private static string Trim(string value)
    {
        value = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return value.Length <= 180 ? value : value[..180] + "…";
    }

    /// <summary>
    /// Compares dotted numeric versions with any segment count (e.g. 0.7.2.6.35).
    /// Non-numeric suffixes on a segment are ignored after the numeric prefix.
    /// </summary>
    internal static int CompareVersions(string left, string right)
    {
        var a = ParseSegments(left);
        var b = ParseSegments(right);
        int len = Math.Max(a.Length, b.Length);
        for (int i = 0; i < len; i++)
        {
            int av = i < a.Length ? a[i] : 0;
            int bv = i < b.Length ? b[i] : 0;
            if (av != bv) return av.CompareTo(bv);
        }
        return 0;
    }

    private static int[] ParseSegments(string version)
    {
        if (string.IsNullOrWhiteSpace(version)) return new[] { 0 };
        string cleaned = version.Trim();
        int plus = cleaned.IndexOf('+');
        if (plus >= 0) cleaned = cleaned[..plus];
        var parts = cleaned.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var numbers = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            int end = 0;
            while (end < part.Length && char.IsDigit(part[end])) end++;
            numbers[i] = end == 0 ? 0 : int.Parse(part[..end]);
        }
        return numbers;
    }
}

internal sealed class ChannelManifestFetch
{
    public bool Ok { get; init; }
    public bool Fresh { get; init; }
    public string? Body { get; init; }
    public string? Error { get; init; }

    public static ChannelManifestFetch FreshBody(string body) => new()
    {
        Ok = true,
        Fresh = true,
        Body = body
    };

    public static ChannelManifestFetch CachedBody(string body, string? freshError) => new()
    {
        Ok = true,
        Fresh = false,
        Body = body,
        Error = freshError
    };

    public static ChannelManifestFetch Failed(string? error) => new()
    {
        Ok = false,
        Fresh = false,
        Error = error
    };
}
