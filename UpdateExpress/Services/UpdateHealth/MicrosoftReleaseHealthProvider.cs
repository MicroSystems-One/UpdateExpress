using System.Net.Http;

namespace UpdateExpress.Services.UpdateHealth;

/// <summary>
/// Checks that the official Windows Release Health documentation can be reached.
/// The public pages are not a supported machine-readable issue feed, so this provider never invents advisories from HTML.
/// </summary>
internal sealed class MicrosoftReleaseHealthProvider
{
    internal static readonly Uri Documentation = new("https://learn.microsoft.com/en-us/windows/release-health/");

    private readonly Func<Uri, CancellationToken, Task<int>> _probe;

    internal MicrosoftReleaseHealthProvider(Func<Uri, CancellationToken, Task<int>>? probe = null)
    {
        _probe = probe ?? ProbeLiveAsync;
    }

    internal async Task<AdvisoryFetchResult> FetchAsync(CancellationToken cancellationToken)
    {
        int status;
        try { status = await _probe(Documentation, cancellationToken).ConfigureAwait(false); }
        catch (Exception ex)
        {
            return new AdvisoryFetchResult
            {
                SourceName = "Windows Release Health",
                Reachable = false,
                IssueListRetrieved = false,
                Detail = "Windows Release Health could not be reached (" + ex.Message + ")."
            };
        }

        bool reachable = status is >= 200 and < 400;
        return new AdvisoryFetchResult
        {
            SourceName = "Windows Release Health",
            Reachable = reachable,
            IssueListRetrieved = false,
            Detail = reachable
                ? "The release-health documentation is reachable. It has no supported machine-readable known-issue feed for a desktop app."
                : "Windows Release Health returned HTTP " + status + "."
        };
    }

    private static async Task<int> ProbeLiveAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("User-Agent", "UpdateExpress");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        return (int)response.StatusCode;
    }
}
