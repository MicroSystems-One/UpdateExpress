using System.Net;
using System.Net.Http;
using System.Text;
using UpdateExpress;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

[CollectionDefinition("AppUpdateChecker", DisableParallelization = true)]
public class AppUpdateCheckerCollection
{
}

[Collection("AppUpdateChecker")]
public class AppUpdateCheckerFetchTests : IDisposable
{
    private const string MainSha = "3e6661a2c1d0461500a964430078ddcbedf329a7";
    private const string NewerVersion = "9.9.9.9";

    public void Dispose() => AppUpdateChecker.HandlerOverride = null;

    [Fact]
    public void Git_advertisement_yields_the_main_commit()
    {
        string advertisement =
            "001e# service=git-upload-pack\n" +
            "0000" +
            "0159" + MainSha + " HEAD\0symref=HEAD:refs/heads/main\n" +
            "003d" + MainSha + " refs/heads/main\n";

        Assert.True(AppUpdateChecker.TryParseMainShaFromGitAdvertisement(advertisement, out string sha));
        Assert.Equal(MainSha, sha);
    }

    [Fact]
    public void Git_pkt_line_without_a_word_boundary_still_yields_main()
    {
        // GitHub prefixes each ref with a 4-hex length, so the SHA is not on a word boundary.
        string advertisement = "003d" + MainSha + " refs/heads/main\n";

        Assert.True(AppUpdateChecker.TryParseMainShaFromGitAdvertisement(advertisement, out string sha));
        Assert.Equal(MainSha, sha);
    }

    [Fact]
    public void Git_advertisement_without_main_is_rejected()
    {
        Assert.False(AppUpdateChecker.TryParseMainShaFromGitAdvertisement(
            "001e# service=git-upload-pack\n0000" + MainSha + " HEAD\n",
            out _));
    }

    [Fact]
    public void Ref_api_json_yields_the_main_commit()
    {
        string json = "{\"ref\":\"refs/heads/main\",\"object\":{\"sha\":\"" + MainSha + "\",\"type\":\"commit\"}}";
        Assert.True(AppUpdateChecker.TryParseMainShaFromRefApi(json, out string sha));
        Assert.Equal(MainSha, sha);
    }

    [Fact]
    public async Task Fresh_check_reads_the_commit_url_and_ignores_a_stale_branch_cache()
    {
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url == AppUpdateChecker.ChannelGitRefsUrl)
                return Text(GitAdvertisement(MainSha));
            if (url == AppUpdateChecker.CommitLatestJsonUrl(MainSha))
                return Text(Manifest(NewerVersion));
            if (url == AppUpdateChecker.LatestJsonUrl)
                return Text(Manifest(ProductVersion.Display));
            return Status(HttpStatusCode.NotFound, "unexpected " + url);
        });
        AppUpdateChecker.HandlerOverride = handler;

        var result = await AppUpdateChecker.CheckAsync();

        Assert.Equal(AppUpdateStatus.UpdateAvailable, result.Status);
        Assert.Equal(NewerVersion, result.AvailableVersion);
        Assert.Equal("abc123", result.Sha256);
        Assert.Equal(
            "https://github.com/MicroSystems-One/UpdateExpress/releases/download/v9.9.9.9/UpdateExpress_v9.9.9.9.exe",
            result.DownloadUrl);
        Assert.Contains(handler.Urls, u => u == AppUpdateChecker.ChannelGitRefsUrl);
        Assert.Contains(handler.Urls, u => u == AppUpdateChecker.CommitLatestJsonUrl(MainSha));
        Assert.DoesNotContain(AppUpdateChecker.LatestJsonUrl, handler.Urls);
        Assert.DoesNotContain(AppUpdateChecker.ChannelRefApiUrl, handler.Urls);
        Assert.DoesNotContain(handler.Urls, u => u.Contains('?', StringComparison.Ordinal) && u.Contains("latest.json", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Fresh_check_reports_up_to_date_when_the_commit_channel_matches()
    {
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url == AppUpdateChecker.ChannelGitRefsUrl)
                return Text(GitAdvertisement(MainSha));
            if (url == AppUpdateChecker.CommitLatestJsonUrl(MainSha))
                return Text(Manifest(ProductVersion.Display));
            return Status(HttpStatusCode.NotFound, "unexpected " + url);
        });
        AppUpdateChecker.HandlerOverride = handler;

        var result = await AppUpdateChecker.CheckAsync();

        Assert.Equal(AppUpdateStatus.UpToDate, result.Status);
        Assert.Equal(ProductVersion.Display, result.AvailableVersion);
        Assert.DoesNotContain(AppUpdateChecker.LatestJsonUrl, handler.Urls);
    }

    [Fact]
    public async Task Git_refs_failure_resolves_main_through_the_unauthenticated_ref_api()
    {
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url == AppUpdateChecker.ChannelGitRefsUrl)
                return Status(HttpStatusCode.Forbidden, "git blocked");
            if (url == AppUpdateChecker.ChannelRefApiUrl)
                return Text("{\"object\":{\"sha\":\"" + MainSha + "\"}}");
            if (url == AppUpdateChecker.CommitLatestJsonUrl(MainSha))
                return Text(Manifest(NewerVersion));
            return Status(HttpStatusCode.NotFound, "unexpected " + url);
        });
        AppUpdateChecker.HandlerOverride = handler;

        var result = await AppUpdateChecker.CheckAsync();

        Assert.Equal(AppUpdateStatus.UpdateAvailable, result.Status);
        Assert.Equal(NewerVersion, result.AvailableVersion);
        Assert.Contains(AppUpdateChecker.ChannelRefApiUrl, handler.Urls);
        Assert.DoesNotContain(AppUpdateChecker.LatestJsonUrl, handler.Urls);
        Assert.DoesNotContain(handler.Urls, u => u.Contains("Authorization", StringComparison.OrdinalIgnoreCase));
        Assert.All(handler.Requests, r => Assert.False(r.Headers.Contains("Authorization")));
    }

    [Fact]
    public async Task Cached_branch_fallback_still_offers_a_newer_version()
    {
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url == AppUpdateChecker.ChannelGitRefsUrl)
                return Status(HttpStatusCode.BadGateway, "refs down");
            if (url == AppUpdateChecker.ChannelRefApiUrl)
                return Status(HttpStatusCode.Forbidden, "rate limited");
            if (url == AppUpdateChecker.LatestJsonUrl)
                return Text(Manifest(NewerVersion));
            return Status(HttpStatusCode.NotFound, "unexpected " + url);
        });
        AppUpdateChecker.HandlerOverride = handler;

        var result = await AppUpdateChecker.CheckAsync();

        Assert.Equal(AppUpdateStatus.UpdateAvailable, result.Status);
        Assert.Equal(NewerVersion, result.AvailableVersion);
        Assert.Contains(AppUpdateChecker.LatestJsonUrl, handler.Urls);
    }

    [Fact]
    public async Task Cached_branch_fallback_does_not_report_up_to_date()
    {
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url == AppUpdateChecker.ChannelGitRefsUrl)
                return Status(HttpStatusCode.BadGateway, "refs down");
            if (url == AppUpdateChecker.ChannelRefApiUrl)
                return Status(HttpStatusCode.Forbidden, "rate limited");
            if (url == AppUpdateChecker.LatestJsonUrl)
                return Text(Manifest(ProductVersion.Display));
            return Status(HttpStatusCode.NotFound, "unexpected " + url);
        });
        AppUpdateChecker.HandlerOverride = handler;

        var result = await AppUpdateChecker.CheckAsync();

        Assert.Equal(AppUpdateStatus.CheckFailed, result.Status);
        Assert.Contains("cannot confirm", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(AppUpdateStatus.UpToDate, result.Status);
    }

    [Fact]
    public async Task Failed_fresh_source_and_failed_fallback_report_check_failed()
    {
        var handler = new StubHandler(_ => Status(HttpStatusCode.BadGateway, "down"));
        AppUpdateChecker.HandlerOverride = handler;

        var result = await AppUpdateChecker.CheckAsync();

        Assert.Equal(AppUpdateStatus.CheckFailed, result.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task Fresh_invalid_json_is_a_failed_check()
    {
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url == AppUpdateChecker.ChannelGitRefsUrl)
                return Text(GitAdvertisement(MainSha));
            if (url == AppUpdateChecker.CommitLatestJsonUrl(MainSha))
                return Text("{");
            return Status(HttpStatusCode.NotFound, "unexpected " + url);
        });
        AppUpdateChecker.HandlerOverride = handler;

        var result = await AppUpdateChecker.CheckAsync();

        Assert.Equal(AppUpdateStatus.CheckFailed, result.Status);
    }

    [Fact]
    public void Version_compare_still_treats_a_later_patch_as_newer()
    {
        Assert.True(AppUpdateChecker.CompareVersions("0.7.2.89", "0.7.2.88") > 0);
        Assert.Equal(0, AppUpdateChecker.CompareVersions("0.7.2.89", "0.7.2.89"));
    }

    private static string GitAdvertisement(string sha) =>
        "001e# service=git-upload-pack\n0000003d" + sha + " refs/heads/main\n";

    private static string Manifest(string version) =>
        "{" +
        "\"version\":\"" + version + "\"," +
        "\"publishedAt\":\"2026-12-21T18:22:41Z\"," +
        "\"releaseNotes\":\"notes\"," +
        "\"downloadUrl\":\"https://github.com/MicroSystems-One/UpdateExpress/releases/download/v" + version + "/UpdateExpress_v" + version + ".exe\"," +
        "\"sha256\":\"abc123\"" +
        "}";

    private static HttpResponseMessage Text(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Status(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "text/plain")
    };

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        public List<string> Urls { get; } = new();
        public List<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.ToString());
            Requests.Add(request);
            return Task.FromResult(_respond(request));
        }
    }
}
