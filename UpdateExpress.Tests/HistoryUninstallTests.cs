using System.IO;
using UpdateExpress.Models;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class HistoryUninstallTests
{
    [Fact]
    public void Successful_uninstallable_windows_update_can_be_offered()
    {
        var entry = Success("KB5034123", "2026-03 Cumulative Update", "update-1");
        var catalog = InstalledWuaRead.From(new[]
        {
            Installed("update-1", "2026-03 Cumulative Update", uninstallable: true, "KB5034123")
        });

        var decision = HistoryUninstall.Evaluate(entry, catalog);

        Assert.True(decision.CanUninstall);
        Assert.Equal("update-1", decision.UpdateId);
        Assert.Equal("", decision.Reason);
    }

    [Fact]
    public void Windows_saying_not_uninstallable_is_refused()
    {
        var entry = Success("KB5034123", "2026-03 Cumulative Update", "update-1");
        var catalog = InstalledWuaRead.From(new[]
        {
            Installed("update-1", "2026-03 Cumulative Update", uninstallable: false, "KB5034123")
        });

        var decision = HistoryUninstall.Evaluate(entry, catalog);

        Assert.False(decision.CanUninstall);
        Assert.Equal(HistoryUninstall.WindowsCannot, decision.Reason);
    }

    [Fact]
    public void Defender_intelligence_is_refused_when_windows_cannot_uninstall_it()
    {
        var entry = Success("KB2267602",
            "Sikkerhetsintelligensoppdatering for Microsoft Defender Antivirus - KB2267602 (versjon 1.467.110.0)",
            "defender-old");
        var catalog = InstalledWuaRead.From(new[]
        {
            Installed("defender-old",
                "Sikkerhetsintelligensoppdatering for Microsoft Defender Antivirus - KB2267602 (versjon 1.467.110.0)",
                uninstallable: false, "KB2267602")
        });

        var decision = HistoryUninstall.Evaluate(entry, catalog);

        Assert.False(decision.CanUninstall);
        Assert.Equal(HistoryUninstall.DefenderCannot, decision.Reason);
    }

    [Fact]
    public void Defender_kb_alone_does_not_match_a_newer_definition()
    {
        var entry = Success("KB2267602",
            "Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.467.110.0)",
            "");
        var catalog = InstalledWuaRead.From(new[]
        {
            Installed("defender-new",
                "Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.467.120.0)",
                uninstallable: true, "KB2267602")
        });

        var decision = HistoryUninstall.Evaluate(entry, catalog);

        Assert.False(decision.CanUninstall);
        Assert.Equal(HistoryUninstall.DefenderCannot, decision.Reason);
    }

    [Fact]
    public void Failed_history_row_is_refused()
    {
        var entry = Success("KB5034123", "2026-03 Cumulative Update", "update-1");
        entry.Status = "Mislykket";
        var catalog = InstalledWuaRead.From(new[]
        {
            Installed("update-1", "2026-03 Cumulative Update", uninstallable: true, "KB5034123")
        });

        var decision = HistoryUninstall.Evaluate(entry, catalog);

        Assert.False(decision.CanUninstall);
        Assert.Equal(HistoryUninstall.OnlySuccessful, decision.Reason);
    }

    [Fact]
    public void Missing_installed_match_is_refused()
    {
        var entry = Success("KB5034123", "2026-03 Cumulative Update", "update-1");
        var decision = HistoryUninstall.Evaluate(entry, InstalledWuaRead.From(Array.Empty<InstalledWuaUpdate>()));

        Assert.False(decision.CanUninstall);
        Assert.Equal(HistoryUninstall.NotInstalled, decision.Reason);
    }

    [Fact]
    public void Unavailable_windows_catalog_does_not_invent_removal()
    {
        var entry = Success("KB5034123", "2026-03 Cumulative Update", "update-1");
        var decision = HistoryUninstall.Evaluate(entry, InstalledWuaRead.Unavailable("COM failed"));

        Assert.False(decision.CanUninstall);
        Assert.Equal(HistoryUninstall.WindowsUnavailable, decision.Reason);
    }

    [Fact]
    public void Program_and_oem_rows_are_refused_without_asking_windows_to_remove_them()
    {
        var catalog = InstalledWuaRead.From(Array.Empty<InstalledWuaUpdate>());
        var program = Success("", "7-Zip", "7zip.7zip");
        program.Category = "Application";
        program.Source = "WinGet";
        var oem = Success("OEM", "Lenovo BIOS", "");
        oem.Category = "Driver / firmware";
        oem.Source = "OEM / Lenovo";
        oem.DriverClassification = "OEM";

        Assert.Equal(HistoryUninstall.ProgramsUnsupported, HistoryUninstall.Evaluate(program, catalog).Reason);
        Assert.Equal(HistoryUninstall.OemUnsupported, HistoryUninstall.Evaluate(oem, catalog).Reason);
    }

    [Fact]
    public void Missing_update_id_does_not_fall_back_to_another_identity_with_the_same_title()
    {
        var entry = Success("", "Intel Graphics Driver", "driver-old");
        entry.Category = "Driver / firmware";
        var catalog = InstalledWuaRead.From(new[]
        {
            Installed("driver-current", "Intel Graphics Driver", uninstallable: true)
        });

        var decision = HistoryUninstall.Evaluate(entry, catalog);
        var runtime = new FakeRuntime(catalog);
        var outcome = HistoryUninstall.UninstallConfirmed(entry, runtime);

        Assert.False(decision.CanUninstall);
        Assert.Equal(HistoryUninstall.NotInstalled, decision.Reason);
        Assert.Equal("", decision.UpdateId);
        Assert.False(outcome.Started);
        Assert.Equal(0, runtime.UninstallCalls);
    }

    [Fact]
    public void Missing_update_id_does_not_fall_back_to_a_unique_kb_match()
    {
        var entry = Success("KB5034123", "2026-03 Cumulative Update", "update-old");
        var catalog = InstalledWuaRead.From(new[]
        {
            Installed("update-current", "2026-03 Cumulative Update", uninstallable: true, "KB5034123")
        });

        var decision = HistoryUninstall.Evaluate(entry, catalog);

        Assert.False(decision.CanUninstall);
        Assert.Equal(HistoryUninstall.NotInstalled, decision.Reason);
    }

    [Fact]
    public void Row_without_an_update_id_can_still_match_a_unique_kb()
    {
        var entry = Success("KB5034123", "2026-03 Cumulative Update", "");
        var catalog = InstalledWuaRead.From(new[]
        {
            Installed("update-1", "2026-03 Cumulative Update", uninstallable: true, "KB5034123")
        });

        var decision = HistoryUninstall.Evaluate(entry, catalog);

        Assert.True(decision.CanUninstall);
        Assert.Equal("update-1", decision.UpdateId);
    }

    [Fact]
    public void SucceededWithErrors_is_not_reported_as_success_when_the_item_result_is_partial()
    {
        var outcome = HistoryUninstall.InterpretUninstallResult(
            jobResultCode: 3, itemResultCode: 3, itemHResult: unchecked((int)0x80240022), rebootRequired: false);

        Assert.True(outcome.Started);
        Assert.False(outcome.Succeeded);
        Assert.StartsWith(HistoryUninstall.Partial, outcome.Message);
        Assert.Contains("0x80240022", outcome.Message);
    }

    [Fact]
    public void Item_success_with_a_failed_hresult_is_not_reported_as_success()
    {
        var outcome = HistoryUninstall.InterpretUninstallResult(
            jobResultCode: 3, itemResultCode: 2, itemHResult: unchecked((int)0x80070643), rebootRequired: false);

        Assert.False(outcome.Succeeded);
        Assert.Contains("0x80070643", outcome.Message);
    }

    [Fact]
    public void Item_success_is_required_even_when_the_job_result_is_succeeded()
    {
        var failed = HistoryUninstall.InterpretUninstallResult(2, 4, unchecked((int)0x80240022), rebootRequired: false);
        var unread = HistoryUninstall.InterpretUninstallResult(2, null, 0, rebootRequired: false);
        var ok = HistoryUninstall.InterpretUninstallResult(2, 2, 0, rebootRequired: true);

        Assert.False(failed.Succeeded);
        Assert.False(unread.Succeeded);
        Assert.True(ok.Succeeded);
        Assert.True(ok.RebootRequired);
        Assert.Equal(HistoryUninstall.SucceededRestart, ok.Message);
    }

    [Fact]
    public void UninstallConfirmed_does_not_call_runtime_when_windows_cannot_uninstall()
    {
        var runtime = new FakeRuntime(InstalledWuaRead.From(new[]
        {
            Installed("update-1", "2026-03 Cumulative Update", uninstallable: false, "KB5034123")
        }));
        var entry = Success("KB5034123", "2026-03 Cumulative Update", "update-1");

        var outcome = HistoryUninstall.UninstallConfirmed(entry, runtime);

        Assert.False(outcome.Started);
        Assert.False(outcome.Succeeded);
        Assert.Equal(HistoryUninstall.WindowsCannot, outcome.Message);
        Assert.Equal(0, runtime.UninstallCalls);
    }

    [Fact]
    public void UninstallConfirmed_starts_only_for_the_matching_uninstallable_id()
    {
        var runtime = new FakeRuntime(InstalledWuaRead.From(new[]
        {
            Installed("update-1", "2026-03 Cumulative Update", uninstallable: true, "KB5034123")
        }));
        var entry = Success("KB5034123", "2026-03 Cumulative Update", "update-1");

        var outcome = HistoryUninstall.UninstallConfirmed(entry, runtime);

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, runtime.UninstallCalls);
        Assert.Equal("update-1", runtime.LastUninstallId);
    }

    [Fact]
    public void History_uninstall_button_is_enabled_only_after_history_is_idle()
    {
        Assert.False(HistoryUninstall.ButtonEnabled(showingHistory: true, busy: true));
        Assert.True(HistoryUninstall.ButtonEnabled(showingHistory: true, busy: false));
        Assert.False(HistoryUninstall.ButtonEnabled(showingHistory: false, busy: false));

        string code = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml.cs"));
        int load = code.IndexOf("private async Task LoadAsync(", StringComparison.Ordinal);
        Assert.True(load >= 0);
        string loadBody = code.Substring(load, 1800);
        int busyClear = loadBody.LastIndexOf("_busy = false;", StringComparison.Ordinal);
        int refresh = loadBody.LastIndexOf("RefreshHistoryUninstallButton();", StringComparison.Ordinal);
        Assert.True(busyClear >= 0 && refresh > busyClear);
        Assert.Contains("HistoryUninstall.ButtonEnabled(_showingHistory, _busy)", code);
    }

    [Fact]
    public void History_click_asks_before_uninstall_and_norwegian_strings_exist()
    {
        string root = RepoRoot();
        string click = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.HistoryUninstall.cs"));
        string details = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));

        int confirm = click.IndexOf("HistoryUninstall.ConfirmPrompt", StringComparison.Ordinal);
        int uninstall = click.IndexOf("HistoryUninstall.UninstallConfirmed", StringComparison.Ordinal);
        Assert.True(confirm >= 0 && uninstall > confirm);
        Assert.Contains("MessageBoxResult.Yes", click);
        Assert.Contains("MessageBoxResult.No", click);
        Assert.DoesNotContain("Uninstall is not implemented.", details);
        Assert.Contains("HistoryUninstall.DetailsHint", details);

        foreach (string key in new[]
        {
            HistoryUninstall.SelectOne,
            HistoryUninstall.SelectOnlyOne,
            HistoryUninstall.OnlySuccessful,
            HistoryUninstall.ProgramsUnsupported,
            HistoryUninstall.OemUnsupported,
            HistoryUninstall.WindowsUnavailable,
            HistoryUninstall.NotInstalled,
            HistoryUninstall.DefenderCannot,
            HistoryUninstall.WindowsCannot,
            HistoryUninstall.ConfirmPrompt,
            HistoryUninstall.ConfirmCaption,
            HistoryUninstall.Checking,
            HistoryUninstall.Uninstalling,
            HistoryUninstall.Cancelled,
            HistoryUninstall.Succeeded,
            HistoryUninstall.SucceededRestart,
            HistoryUninstall.Failed,
            HistoryUninstall.Partial,
            HistoryUninstall.DetailsHint
        })
        {
            Assert.True(UiStrings.Norwegian.ContainsKey(key), key);
            Assert.False(string.IsNullOrWhiteSpace(UiStrings.Norwegian[key]), key);
            Assert.NotEqual(key, UiStrings.Norwegian[key]);
        }
    }

    [Fact]
    public void Tests_never_call_the_live_wua_uninstall_runtime()
    {
        string tests = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress.Tests", "HistoryUninstallTests.cs"));
        string runtime = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "HistoryUninstall.cs"));
        Assert.DoesNotContain("new " + "WuaHistoryUninstallRuntime", tests);
        Assert.DoesNotContain("installer." + "Uninstall", tests);
        Assert.Contains("GetUpdateResult(0)", runtime);
        Assert.Contains("InterpretUninstallResult", runtime);
        Assert.DoesNotContain("code is 2 or 3", runtime);
    }

    private static UpdateEntry Success(string kb, string title, string updateId) => new()
    {
        KB = kb,
        Title = title,
        UpdateId = updateId,
        Status = "Vellykket",
        Category = "Programvare / sikkerhet",
        Source = "WUA-historikk"
    };

    private static InstalledWuaUpdate Installed(string id, string title, bool uninstallable, params string[] kbs) => new()
    {
        UpdateId = id,
        Title = title,
        IsUninstallable = uninstallable,
        Kbs = kbs
    };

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

    private sealed class FakeRuntime : IHistoryUninstallRuntime
    {
        private readonly InstalledWuaRead _read;
        public int UninstallCalls { get; private set; }
        public string LastUninstallId { get; private set; } = "";

        public FakeRuntime(InstalledWuaRead read) => _read = read;

        public InstalledWuaRead ReadInstalled() => _read;

        public HistoryUninstallOutcome Uninstall(string updateId)
        {
            UninstallCalls++;
            LastUninstallId = updateId;
            return new HistoryUninstallOutcome
            {
                Started = true,
                Succeeded = true,
                Message = HistoryUninstall.Succeeded
            };
        }
    }
}
