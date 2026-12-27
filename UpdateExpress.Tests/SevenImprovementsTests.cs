using System.IO;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.OemDrivers;
using UpdateExpress.Services.UpdateHealth;
using Xunit;

namespace UpdateExpress.Tests;

public class SevenImprovementsTests
{
    [Fact]
    public void Unsigned_self_update_package_is_accepted_and_recorded_as_unsigned()
    {
        string path = Path.Combine(Path.GetTempPath(), "ue-unsigned-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(path, new byte[4096]);
        try
        {
            var signature = AuthenticodeSignature.Read(path);
            Assert.False(signature.SignaturePresent);
            var decision = PackageAuthenticode.Evaluate(signature, PackageAuthenticode.SelfUpdatePublishers, allowUnsigned: true);
            Assert.True(decision.Accepted);
            Assert.True(decision.Unsigned);
            AppUpdateInstaller.VerifyAuthenticode(path);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    [Fact]
    public void Present_invalid_signature_is_rejected_for_self_update()
    {
        var invalid = new AuthenticodeSignature(false, unchecked((int)0x80096010), "", "", "", "", SignaturePresent: true);
        var decision = PackageAuthenticode.Evaluate(invalid, PackageAuthenticode.SelfUpdatePublishers, allowUnsigned: true);
        Assert.False(decision.Accepted);
        Assert.False(decision.Unsigned);
    }

    [Fact]
    public void Present_signature_from_another_publisher_is_rejected_for_self_update()
    {
        var other = new AuthenticodeSignature(true, 0, "Contoso", "Contoso Ltd", "Contoso Root", "Contoso Ltd", SignaturePresent: true);
        var decision = PackageAuthenticode.Evaluate(other, PackageAuthenticode.SelfUpdatePublishers, allowUnsigned: true);
        Assert.False(decision.Accepted);
    }

    [Fact]
    public void Present_signature_from_expected_self_update_publisher_is_accepted()
    {
        var expected = new AuthenticodeSignature(true, 0, "MicroSystems", "MicroSystems", "Root", "Root Org", SignaturePresent: true);
        var decision = PackageAuthenticode.Evaluate(expected, PackageAuthenticode.SelfUpdatePublishers, allowUnsigned: true);
        Assert.True(decision.Accepted);
        Assert.False(decision.Unsigned);
    }

    [Fact]
    public void Oem_package_with_a_failed_present_signature_is_not_kept()
    {
        string path = Path.Combine(Path.GetTempPath(), "ue-oem-unsigned-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(path, new byte[2048]);
        try
        {
            var unsigned = Assert.Throws<InvalidOperationException>(() =>
                OemPackageDownload.VerifyPackageSignature(path, "Dell", "https://dl.dell.com/folder/package.exe"));
            Assert.Contains("Authenticode", unsigned.Message);
            Assert.False(File.Exists(path));
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }

        var failed = PackageAuthenticode.Evaluate(
            new AuthenticodeSignature(false, unchecked((int)0x80096010), "", "", "", "", SignaturePresent: true),
            PackageAuthenticode.OemPublishers("Dell", "https://dl.dell.com/x.exe"),
            allowUnsigned: false);
        Assert.False(failed.Accepted);

        var wrongPublisher = PackageAuthenticode.Evaluate(
            new AuthenticodeSignature(true, 0, "Other", "Other Vendor", "Root", "Root", SignaturePresent: true),
            PackageAuthenticode.OemPublishers("Lenovo", "https://download.lenovo.com/x.exe"),
            allowUnsigned: false);
        Assert.False(wrongPublisher.Accepted);

        var dell = PackageAuthenticode.Evaluate(
            new AuthenticodeSignature(true, 0, "Dell Inc", "Dell Inc.", "Root", "Root", SignaturePresent: true),
            PackageAuthenticode.OemPublishers("Dell", "https://dl.dell.com/x.exe"),
            allowUnsigned: false);
        Assert.True(dell.Accepted);
    }

    [Fact]
    public void Publisher_match_requires_an_exact_normalized_identity()
    {
        var consulting = new AuthenticodeSignature(true, 0, "MicroSystems Consulting Ltd", "MicroSystems Consulting Ltd", "Root", "Root", SignaturePresent: true);
        Assert.False(PackageAuthenticode.PublisherMatches(consulting, PackageAuthenticode.SelfUpdatePublishers));
        Assert.False(PackageAuthenticode.Evaluate(consulting, PackageAuthenticode.SelfUpdatePublishers, allowUnsigned: true).Accepted);

        var microsystems = new AuthenticodeSignature(true, 0, "  microsystems  ", "MicroSystems", "Root", "Root", SignaturePresent: true);
        Assert.True(PackageAuthenticode.PublisherMatches(microsystems, PackageAuthenticode.SelfUpdatePublishers));

        var dellSubstring = new AuthenticodeSignature(true, 0, "Dell Backup Tools", "NotDell Software LLC", "Root", "Root", SignaturePresent: true);
        Assert.False(PackageAuthenticode.PublisherMatches(dellSubstring, PackageAuthenticode.OemPublishers("Dell", "https://dl.dell.com/x.exe")));

        var dellExact = new AuthenticodeSignature(true, 0, "Dell Inc.", "Dell Inc.", "Root", "Root", SignaturePresent: true);
        Assert.True(PackageAuthenticode.PublisherMatches(dellExact, PackageAuthenticode.OemPublishers("Dell", "https://dl.dell.com/x.exe")));
    }

    [Fact]
    public void Proxy_copy_says_the_saved_profile_is_only_for_this_apps_connection_test()
    {
        const string english = "The saved profile is only for this app's connection test. The test result is not a verdict for Windows Update or WinGet. Saving does not change Windows, Windows Update, WinGet, or the system proxy. When PAC is enabled, the connection test downloads and runs the PAC script.";
        Assert.Contains("bare denne appens tilkoblingstest", UiStrings.Norwegian[english]);
        Assert.Contains("ikke en vurdering av Windows Update eller WinGet", UiStrings.Norwegian[english]);
        string proxy = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "ProxySettingsView.cs"));
        Assert.Contains(english, proxy);
        Assert.DoesNotContain("netsh winhttp set proxy", proxy, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("InternetSetOption", proxy, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Uhp_without_an_issue_list_is_unknown_not_ok()
    {
        var report = UpdateHealthProtectionService.Evaluate(
            new LocalUpdateInventory { InventoryComplete = true },
            Array.Empty<UpdateAdvisory>(),
            new AdvisorySourceState { AnySourceReachable = true, IssueListRetrieved = false },
            DateTimeOffset.Now,
            TimeSpan.FromMinutes(60));
        Assert.Equal("Ikke tilgjengelig", report.HeaderStatus);
        Assert.NotEqual("OK", report.HeaderStatus);
        Assert.Equal("Ukjent", UpdateHealthProtectionService.SidebarHeaderStatus(report.HeaderStatus, norwegian: true));
        Assert.Equal("Unknown", UpdateHealthProtectionService.SidebarHeaderStatus(report.HeaderStatus, norwegian: false));
        string ui = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.UpdateHealth.cs"));
        Assert.Contains("Ikke kontrollert", ui);
        Assert.Contains("Not checked", ui);
    }

    [Fact]
    public void History_pdf_does_not_claim_the_computer_is_up_to_date_from_history_alone()
    {
        var noneFailed = HistoryPdfReport.ClosingLines(4, 0, "2026-12-24 12:00:00 +01:00");
        Assert.DoesNotContain("This computer is up to date.", noneFailed.Headline);
        Assert.Contains("does not confirm that this computer is up to date", noneFailed.Headline);
        Assert.Contains("fresh update search", noneFailed.Detail);

        string path = Path.Combine(Path.GetTempPath(), "ue-history-" + Guid.NewGuid().ToString("N") + ".pdf");
        try
        {
            HistoryPdfReport.Write(path, new[]
            {
                new UpdateEntry { Title = "Cumulative Update", Status = "Vellykket", Date = "2026-12-01", KB = "KB1", Category = "Programvare / sikkerhet", Source = "WUA" }
            }, "All displayed history entries");
            string pdf = File.ReadAllText(path);
            Assert.DoesNotContain("This computer is up to date.", pdf);
            Assert.Contains("does not confirm that this computer is up to date", pdf);
            Assert.Contains("fresh update search", pdf);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    [Fact]
    public void History_pdf_closing_detail_is_wrapped_and_keeps_the_fresh_search_rule()
    {
        var wrapped = HistoryPdfReport.ClosingPdfLines(4, 0, "2026-12-24 12:00:00 +01:00");
        Assert.True(wrapped.Count >= 3);
        Assert.All(wrapped, line => Assert.True(line.Length <= HistoryPdfReport.ClosingWrapWidth, line));
        Assert.Contains("does not confirm that this computer is up to date", string.Join(" ", wrapped));
        Assert.Contains("fresh update search is required", string.Join(" ", wrapped));
        Assert.DoesNotContain(wrapped, line => line.Contains("This computer is up to date.", StringComparison.Ordinal));

        var empty = HistoryPdfReport.ClosingPdfLines(0, 0, "2026-12-24 12:00:00 +01:00");
        Assert.All(empty, line => Assert.True(line.Length <= HistoryPdfReport.ClosingWrapWidth, line));
        Assert.Contains("fresh update search is required", string.Join(" ", empty));
    }

    [Fact]
    public void Quick_and_medium_repair_are_different_and_only_medium_renames_the_cache()
    {
        var quick = WindowsUpdateFixService.PlannedSteps(WindowsUpdateFixLevel.Quick);
        var medium = WindowsUpdateFixService.PlannedSteps(WindowsUpdateFixLevel.Medium);
        var deep = WindowsUpdateFixService.PlannedSteps(WindowsUpdateFixLevel.Deep);

        Assert.False(quick.SequenceEqual(medium));
        Assert.DoesNotContain("Rename SoftwareDistribution", quick);
        Assert.DoesNotContain("Rename catroot2", quick);
        Assert.DoesNotContain("SFC /scannow", quick);
        Assert.Contains("Rename SoftwareDistribution", medium);
        Assert.Contains("Rename catroot2", medium);
        Assert.Contains("SFC /scannow", medium);
        Assert.Contains("DISM /RestoreHealth", deep);
        Assert.False(WindowsUpdateFixService.RenamesUpdateCache(WindowsUpdateFixLevel.Quick));
        Assert.True(WindowsUpdateFixService.RenamesUpdateCache(WindowsUpdateFixLevel.Medium));
        Assert.DoesNotContain("Same steps as Quick", WindowsUpdateFixService.Describe(WindowsUpdateFixLevel.Medium));

        Assert.Contains("gir SoftwareDistribution og catroot2 nye navn",
            UiStrings.Norwegian["Warning: Medium and Deep fix rename SoftwareDistribution and catroot2. Windows' own update history list is empty afterwards. The folders are renamed to backup names, not deleted."]);
        string dialog = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "WindowsUpdateFixDialog.xaml.cs"));
        Assert.Contains("Warning: Medium and Deep fix rename SoftwareDistribution and catroot2", dialog);
        Assert.Contains("Quick fix does not rename SoftwareDistribution or catroot2.", dialog);
    }

    [Fact]
    public void Updates_page_says_optional_preview_and_feature_updates_are_not_installed_here()
    {
        const string english = "Optional, preview, and feature updates are not installed from this app. Open Windows Settings to install them.";
        Assert.Equal(
            "Valgfrie oppdateringer, forhåndsvisninger og funksjonsoppdateringer installeres ikke fra denne appen. Åpne Windows-innstillinger for å installere dem.",
            UiStrings.Norwegian[english]);
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        Assert.Contains("x:Name=\"OptionalInstallNotice\"", xaml);
        Assert.Contains(english, xaml);
        string reader = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "WindowsUpdateReader.cs"));
        Assert.Contains("SafeDefault = category == \"Programvare / sikkerhet\"", reader);
    }

    [Fact]
    public void Readme_states_the_version_on_main()
    {
        string readme = File.ReadAllText(Path.Combine(RepoRoot(), "README.md"));
        string csproj = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "UpdateExpress.csproj"));
        Assert.Contains("<Version>0.7.3.11</Version>", csproj);
        Assert.Contains("**Current version:** 0.7.3.11", readme);
        Assert.Contains("UpdateExpress_v0.7.3.11.exe", readme);
        Assert.DoesNotContain("0.7.2.54", readme);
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
}
