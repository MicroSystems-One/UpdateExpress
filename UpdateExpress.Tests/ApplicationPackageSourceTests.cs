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
            ["choco"] = false
        };

        var result = await ChocolateyReader.ScanAsync();
        Assert.Empty(result.Updates);
        Assert.Contains("not installed", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(result.ScanFailed);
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
    public void Chocolatey_exit_code_2_is_acceptable_when_updates_were_parsed()
    {
        var updates = ChocolateyReader.ParseOutdated("git|2.43.0|2.44.0|false");
        Assert.True(ChocolateyReader.IsAcceptableOutdatedExit(2, updates.Count));
        Assert.False(ChocolateyReader.IsAcceptableOutdatedExit(2, 0));
    }

    [Fact]
    public void Cmd_shim_launches_through_cmd_exe()
    {
        var psi = ExternalPackageProcess.BuildStartInfo(@"C:\Program Files\nodejs\npm.cmd", new[] { "outdated", "-g" });
        Assert.Equal("cmd.exe", psi.FileName);
        Assert.Contains("/s /c", psi.Arguments, StringComparison.Ordinal);
        Assert.Contains("\"C:\\Program Files\\nodejs\\npm.cmd\"", psi.Arguments, StringComparison.Ordinal);
        Assert.Contains("\"outdated\"", psi.Arguments, StringComparison.Ordinal);
    }

    [Fact]
    public void Cmd_shim_under_program_files_x86_keeps_the_quoted_path()
    {
        string arguments = ExternalPackageProcess.BuildCmdArguments(
            @"C:\Program Files (x86)\nodejs\npm.cmd",
            new[] { "outdated", "-g", "--json" });
        Assert.Equal(
            "/d /s /c \"\"C:\\Program Files (x86)\\nodejs\\npm.cmd\" \"outdated\" \"-g\" \"--json\"\"",
            arguments);
    }

    [Fact]
    public void Chocolatey_reboot_exit_codes_count_as_successful_upgrades()
    {
        Assert.True(ApplicationPackageManagers.IsSuccessfulUpgradeExit(ApplicationPackageManagers.Chocolatey, 0));
        Assert.True(ApplicationPackageManagers.IsSuccessfulUpgradeExit(ApplicationPackageManagers.Chocolatey, 3010));
        Assert.True(ApplicationPackageManagers.IsSuccessfulUpgradeExit(ApplicationPackageManagers.Chocolatey, 1641));
        Assert.False(ApplicationPackageManagers.IsSuccessfulUpgradeExit(ApplicationPackageManagers.Chocolatey, 1));
        Assert.False(ApplicationPackageManagers.IsSuccessfulUpgradeExit(ApplicationPackageManagers.Npm, 3010));
        Assert.True(ApplicationPackageManagers.IndicatesRebootRequired(ApplicationPackageManagers.Chocolatey, 3010, ""));
        Assert.True(ApplicationPackageManagers.IndicatesRebootRequired(ApplicationPackageManagers.Chocolatey, 1641, ""));
        Assert.False(ApplicationPackageManagers.IndicatesRebootRequired(ApplicationPackageManagers.Npm, 3010, ""));
    }

    [Fact]
    public void Ps1_shim_launches_through_powershell_file()
    {
        var psi = ExternalPackageProcess.BuildStartInfo(@"C:\scoop\shims\scoop.ps1", new[] { "status" });
        Assert.Equal("powershell.exe", psi.FileName);
        Assert.Equal("-File", psi.ArgumentList[3]);
        Assert.Equal(@"C:\scoop\shims\scoop.ps1", psi.ArgumentList[4]);
    }

    [Fact]
    public void Scoop_status_table_rows_are_parsed_without_prose_or_invalid_versions()
    {
        const string raw = """
            Name    Installed Version    Latest Version    Missing Dependencies    Info
            nodejs  23.6.0              23.7.0
            curl    8.1.2               8.5.0             7zip
            broken  1.0.0
            held    2.0.0               -
            Updates are available for:
            """;
        var updates = ScoopReader.ParseStatusTable(raw);
        Assert.Equal(2, updates.Count);
        Assert.Contains(updates, u => u.Id == "nodejs" && u.Available == "23.7.0");
        Assert.Contains(updates, u => u.Id == "curl");
        Assert.DoesNotContain(updates, u => u.Id == "broken");
        Assert.DoesNotContain(updates, u => u.Id == "held");
        Assert.DoesNotContain(updates, u => u.Id == "Updates");
    }

    [Fact]
    public void Scoop_tab_separated_plain_text_is_parsed()
    {
        const string raw = "nodejs\t23.6.0\t23.7.0\ncurl\t8.1.2\t8.5.0\n";
        var updates = ScoopReader.ParseTabSeparated(raw);
        Assert.Equal(2, updates.Count);
    }

    [Fact]
    public void Scoop_legacy_quoted_lines_still_parse()
    {
        const string raw = """
            Updates are available for:
                '7zip' (19.00 -> 21.07)
            """;
        var updates = ScoopReader.ParseLegacyStatus(raw);
        Assert.Single(updates);
        Assert.Equal("7zip", updates[0].Id);
    }

    [Fact]
    public void Npm_outdated_json_is_parsed_from_stdout()
    {
        const string json = """
            {
              "typescript": { "current": "5.3.3", "wanted": "5.4.2", "latest": "5.4.2" }
            }
            """;
        var updates = NpmReader.ParseOutdatedJson(json);
        Assert.Single(updates);
        Assert.Equal("5.4.2", updates[0].Available);
    }

    [Fact]
    public void Npm_outdated_json_survives_trailing_stderr_warning()
    {
        const string mixed = """
            {"typescript":{"current":"5.3.3","wanted":"5.4.2","latest":"5.4.2"}}
            npm warn Unknown user config "foo". This will stop working in the next major version of npm.
            """;
        var updates = NpmReader.ParseOutdatedJson("", mixed);
        Assert.Single(updates);
        Assert.Equal("typescript", updates[0].Id);
    }

    [Fact]
    public void Duplicate_apps_prefer_winget_row_for_same_id()
    {
        var winget = new AppUpdate("Git", "Git.Git", "2.43.0", "2.44.0", "winget");
        var choco = new AppUpdate("git", "Git.Git", "2.43.0", "2.44.0", "", ApplicationPackageManagers.Chocolatey);
        var merged = ApplicationUpdateMerger.MergeWithoutDuplicates(new[] { choco, winget });
        Assert.Single(merged);
        Assert.Equal(ApplicationPackageManagers.WinGet, merged[0].PackageManager);
    }

    [Fact]
    public void Partial_name_overlap_is_not_treated_as_duplicate()
    {
        var chrome = new AppUpdate("Chrome", "Google.Chrome", "1", "2", "winget");
        var chromeFull = new AppUpdate("Google Chrome", "Other.Chrome", "1", "2", "", ApplicationPackageManagers.Chocolatey);
        var merged = ApplicationUpdateMerger.MergeWithoutDuplicates(new[] { chrome, chromeFull });
        Assert.Equal(2, merged.Count);
    }

    [Fact]
    public void Failed_extra_source_merge_still_includes_winget_rows()
    {
        var winget = new AppUpdate("Edge", "Microsoft.Edge", "1.0", "2.0", "winget");
        var merged = ApplicationUpdateScanner.MergeCollected(new[] { winget }, Array.Empty<AppUpdate>());
        Assert.Single(merged);
        Assert.Equal("Microsoft.Edge", merged[0].Id);
    }

    [Fact]
    public void Inventory_not_established_when_winget_failed_and_no_updates()
    {
        Assert.False(ApplicationUpdateScanner.EvaluateApplicationInventoryEstablished(
            wingetInventoryEstablished: false,
            mergedUpdateCount: 0));
        var scan = new ApplicationScanResult([], "", "", ["WinGet timed out"], false, WingetInventoryEstablished: false);
        Assert.True(ApplicationUpdateScanner.ShouldTreatAsFailedInventory(scan));
        Assert.False(ApplicationUpdateScanner.ShouldPersistApplicationScan(scan));
        Assert.False(ApplicationUpdateScanner.ShouldWriteAvailableCache(scan));
    }

    [Fact]
    public void Install_verification_never_completes_when_winget_inventory_incomplete()
    {
        const string completed = "Completed";
        const string notVerified = "Not verified";
        Assert.Equal(
            notVerified,
            ApplicationUpdateScanner.ResolveInstallVerificationState(
                wingetInventoryEstablished: false,
                remainsInUpgradeList: false,
                isVerifyingState: true,
                completed,
                notVerified));
        Assert.Equal(
            completed,
            ApplicationUpdateScanner.ResolveInstallVerificationState(
                wingetInventoryEstablished: true,
                remainsInUpgradeList: false,
                isVerifyingState: true,
                completed,
                notVerified));
    }

    [Fact]
    public void Visible_application_scan_notice_when_winget_failed_with_extras()
    {
        var partial = new ApplicationScanResult(
            [new AppUpdate("uecheck", "uecheck", "1", "2", "", ApplicationPackageManagers.Scoop)],
            "",
            "",
            ["WinGet timed out"],
            ApplicationInventoryEstablished: true,
            WingetInventoryEstablished: false);
        Assert.True(ApplicationUpdateScanner.RequiresVisibleApplicationScanCaveat(partial, resultsPersisted: true));
        var notice = ApplicationUpdateScanner.ResolveVisibleApplicationScanNotice(partial, resultsPersisted: true);
        Assert.NotNull(notice);
        Assert.Equal("WinGet scan failed.", notice!.TitleEnglish);
        Assert.Contains("other sources", notice.DetailEnglish!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Visible_application_scan_notice_when_inventory_not_persisted()
    {
        var failed = new ApplicationScanResult(
            [],
            "",
            "",
            ["WinGet timed out"],
            ApplicationInventoryEstablished: false,
            WingetInventoryEstablished: false);
        Assert.True(ApplicationUpdateScanner.RequiresVisibleApplicationScanCaveat(failed, resultsPersisted: false));
        var notice = ApplicationUpdateScanner.ResolveVisibleApplicationScanNotice(failed, resultsPersisted: false);
        Assert.NotNull(notice);
        Assert.Contains("incomplete", notice!.TitleEnglish, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("WinGet timed out", notice.DetailEnglish);
        Assert.Null(ApplicationUpdateScanner.ResolveVisibleApplicationScanNotice(
            new ApplicationScanResult([], "", "", [], true, WingetInventoryEstablished: true),
            resultsPersisted: true));
    }

    [Fact]
    public void Applications_prompt_is_not_reconciled_after_partial_winget_failed_scan()
    {
        var partial = new ApplicationScanResult(
            [new AppUpdate("git", "git", "1", "2", "", ApplicationPackageManagers.Chocolatey)],
            "",
            "",
            ["WinGet timed out"],
            ApplicationInventoryEstablished: true,
            WingetInventoryEstablished: false);
        Assert.False(ApplicationUpdateScanner.ShouldReconcileApplicationsPrompt(partial));
        Assert.True(ApplicationUpdateScanner.ShouldReconcileApplicationsPrompt(
            new ApplicationScanResult([], "", "", [], true, WingetInventoryEstablished: true)));
    }

    [Fact]
    public void Winget_failure_blocks_empty_automation_outcome_when_extra_rows_not_actionable()
    {
        var scan = new ApplicationScanResult(
            [new AppUpdate("git", "git", "1", "2", "", ApplicationPackageManagers.Chocolatey)],
            "",
            "",
            ["WinGet timed out"],
            ApplicationInventoryEstablished: true,
            WingetInventoryEstablished: false);
        Assert.True(ApplicationUpdateScanner.ShouldDeferAutomationEmptyOutcome(scan, 0));
        Assert.False(ApplicationUpdateScanner.CanReportNoApplicationUpgradesPending(scan, 0));
        Assert.False(ApplicationUpdateScanner.ShouldDeferAutomationEmptyOutcome(scan, 1));
        Assert.True(ApplicationUpdateScanner.CanReportNoApplicationUpgradesPending(
            new ApplicationScanResult([], "", "", [], true, WingetInventoryEstablished: true),
            0));
    }

    [Fact]
    public void Failed_extra_source_blocks_empty_and_verified_outcomes()
    {
        var scan = new ApplicationScanResult(
            [],
            "",
            "",
            ["npm exited with code 1; results may be incomplete."],
            ApplicationInventoryEstablished: true,
            WingetInventoryEstablished: true,
            ExtraSourcesEstablished: false);
        Assert.False(ApplicationUpdateScanner.ShouldPersistApplicationScan(scan));
        Assert.True(ApplicationUpdateScanner.ShouldDeferAutomationEmptyOutcome(scan, 0));
        Assert.False(ApplicationUpdateScanner.CanReportNoApplicationUpgradesPending(scan, 0));
        Assert.False(ApplicationUpdateScanner.ShouldReconcileApplicationsPrompt(scan));
        Assert.True(ApplicationUpdateScanner.RequiresVisibleApplicationScanCaveat(scan, resultsPersisted: false));
        var notice = ApplicationUpdateScanner.ResolveVisibleApplicationScanNotice(scan, resultsPersisted: false);
        Assert.NotNull(notice);
        Assert.Contains("incomplete", notice!.TitleEnglish, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            "Not verified",
            ApplicationUpdateScanner.ResolveInstallVerificationState(
                wingetInventoryEstablished: true,
                remainsInUpgradeList: false,
                isVerifyingState: true,
                "Completed",
                "Not verified",
                extraSourcesEstablished: false));
    }

    [Fact]
    public void Automation_cache_refresh_skipped_when_rescan_inventory_incomplete()
    {
        var incomplete = new ApplicationScanResult(
            [],
            "",
            "",
            ["WinGet timed out"],
            ApplicationInventoryEstablished: false,
            WingetInventoryEstablished: false);
        Assert.False(ApplicationUpdateScanner.ShouldWriteAvailableCache(incomplete));

        var partial = new ApplicationScanResult(
            [new AppUpdate("git", "git", "1", "2", "", ApplicationPackageManagers.Chocolatey)],
            "",
            "",
            ["WinGet timed out"],
            ApplicationInventoryEstablished: true,
            WingetInventoryEstablished: false);
        Assert.True(ApplicationUpdateScanner.ShouldWriteAvailableCache(partial));
    }

    [Fact]
    public void Inventory_established_when_winget_ok_or_extra_sources_found_updates()
    {
        Assert.True(ApplicationUpdateScanner.EvaluateApplicationInventoryEstablished(
            wingetInventoryEstablished: true,
            mergedUpdateCount: 0));
        Assert.True(ApplicationUpdateScanner.EvaluateApplicationInventoryEstablished(
            wingetInventoryEstablished: false,
            mergedUpdateCount: 2));
        Assert.False(ApplicationUpdateScanner.EvaluateApplicationInventoryEstablished(
            wingetInventoryEstablished: false,
            mergedUpdateCount: 0));
        var partial = new ApplicationScanResult(
            [new AppUpdate("git", "git", "1", "2", "", ApplicationPackageManagers.Chocolatey)],
            "",
            "",
            ["WinGet timed out"],
            ApplicationInventoryEstablished: true,
            WingetInventoryEstablished: false);
        Assert.True(ApplicationUpdateScanner.ShouldPersistApplicationScan(partial));
        Assert.Equal("WinGet timed out", ApplicationUpdateScanner.PrimaryWingetFailureNote(partial));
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