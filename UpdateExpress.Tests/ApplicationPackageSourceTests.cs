using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class ApplicationPackageSourceTests
{
    public ApplicationPackageSourceTests()
    {
        PackageManagerToolProbe.AvailabilityOverride = null;
    }

    [Fact]
    public async Task Missing_chocolatey_is_skipped_without_throwing()
    {
        PackageManagerToolProbe.AvailabilityOverride = new Dictionary<string, bool>
        {
            ["choco"] = false,
            ["winget"] = false,
            ["scoop"] = false,
            ["npm"] = false
        };

        var result = await ChocolateyReader.ScanAsync();
        Assert.Empty(result.Updates);
        Assert.Contains("not installed", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Chocolatey_outdated_lines_are_parsed()
    {
        const string raw = "git|2.43.0|2.44.0|false\ngooglechrome|131.0.6778.86|131.0.6778.109|false\npinned|1.0|2.0|true\n";
        var updates = ChocolateyReader.ParseOutdated(raw);
        Assert.Equal(2, updates.Count);
        Assert.All(updates, u => Assert.Equal(ApplicationPackageManagers.Chocolatey, u.PackageManager));
        Assert.Equal("git", updates[0].Id);
        Assert.Equal("2.44.0", updates[0].Available);
    }

    [Fact]
    public void Scoop_status_lines_are_parsed()
    {
        const string raw = """
            Updates are available for:
                '7zip' (19.00 -> 21.07)
                'curl' (8.1.2 -> 8.5.0)
            """;
        var updates = ScoopReader.ParseStatus(raw);
        Assert.Equal(2, updates.Count);
        Assert.Equal("7zip", updates[0].Id);
        Assert.Equal(ApplicationPackageManagers.Scoop, updates[0].PackageManager);
    }

    [Fact]
    public void Npm_outdated_json_is_parsed()
    {
        const string json = """
            {
              "typescript": { "current": "5.3.3", "wanted": "5.4.2", "latest": "5.4.2" },
              "npm": { "current": "10.2.0", "wanted": "10.5.0", "latest": "10.5.0" }
            }
            """;
        var updates = NpmReader.ParseOutdatedJson(json);
        Assert.Equal(2, updates.Count);
        Assert.Equal("5.4.2", updates[0].Available);
        Assert.Equal(ApplicationPackageManagers.Npm, updates[1].PackageManager);
    }

    [Fact]
    public void Duplicate_apps_prefer_winget_row()
    {
        var winget = new AppUpdate("Google Chrome", "Google.Chrome", "131.0.1", "131.0.2", "winget");
        var choco = new AppUpdate("googlechrome", "googlechrome", "131.0.1", "131.0.2", "", ApplicationPackageManagers.Chocolatey);
        var merged = ApplicationUpdateMerger.MergeWithoutDuplicates(new[] { choco, winget });
        Assert.Single(merged);
        Assert.Equal(ApplicationPackageManagers.WinGet, merged[0].PackageManager);
        Assert.Equal("Google.Chrome", merged[0].Id);
    }

    [Fact]
    public void Merge_keeps_winget_when_extra_source_yields_nothing()
    {
        var wingetOnly = new List<AppUpdate>
        {
            new("App", "Publisher.App", "1.0", "2.0", "winget")
        };
        var merged = ApplicationUpdateMerger.MergeWithoutDuplicates(wingetOnly);
        Assert.Single(merged);
    }

    [Fact]
    public async Task Chocolatey_upgrade_rejects_unsafe_package_id()
    {
        PackageManagerToolProbe.AvailabilityOverride = new Dictionary<string, bool> { ["choco"] = true };
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ChocolateyReader.UpgradeAsync("unsafe id", CancellationToken.None));
    }

    [Fact]
    public async Task Scoop_upgrade_uses_package_id_only()
    {
        PackageManagerToolProbe.AvailabilityOverride = new Dictionary<string, bool> { ["scoop"] = true };
        // Process is not started when id is invalid.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ScoopReader.UpgradeAsync("bad app", CancellationToken.None));
    }

    [Fact]
    public async Task Npm_upgrade_rejects_spaced_package_id()
    {
        PackageManagerToolProbe.AvailabilityOverride = new Dictionary<string, bool> { ["npm"] = true };
        await Assert.ThrowsAsync<ArgumentException>(() =>
            NpmReader.UpgradeAsync("not a package", CancellationToken.None));
    }
}