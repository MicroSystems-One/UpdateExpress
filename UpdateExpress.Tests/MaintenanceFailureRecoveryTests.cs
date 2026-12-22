using System.Globalization;
using UpdateExpress.Models;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class MaintenanceFailureRecoveryTests
{
    private const string DefenderTitle =
        "KB2267602 — Sikkerhetsinnsiktsoppdatering for Microsoft Defender Antivirus – KB2267602 (versjon 1.467.28.0) – Gjeldende kanal (bred)";
    private const string DefenderId = "cdbb87cd-61d4-47b5-bfe8-cfd2cf0105aa";
    private const string OtherDefenderTitle =
        "KB2267602 — Sikkerhetsinnsiktsoppdatering for Microsoft Defender Antivirus – KB2267602 (versjon 1.469.10.0) – Gjeldende kanal (bred)";
    private const string EnglishDefenderTitle =
        "Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.467.28.0)";
    private const string EnglishNewerDefenderTitle =
        "Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.467.118.0)";
    private const string NorwegianIntelligenceTitle =
        "Sikkerhetsintelligensoppdatering for Microsoft Defender Antivirus - KB2267602 (versjon 1.467.28.0)";
    private const string NorwegianNewerIntelligenceTitle =
        "Sikkerhetsintelligensoppdatering for Microsoft Defender Antivirus - KB2267602 (versjon 1.467.118.0)";
    private const string ScepDefenderTitle =
        "Definition Update for System Center Endpoint Protection - KB2267602 (Version 1.467.118.0)";
    private const string DotNetTitle =
        "2025-10 Kumulativ oppdatering for .NET Framework 3.5, 4.8 og 4.8.1 for Windows 10 Version 22H2 for x64 (KB5066747)";
    private const string DotNetId = "22222222-aaaa-4bbb-8ccc-000000000002";
    private const string OtherKbTitle =
        "2026-12 Kumulativ oppdatering for Windows 10 Version 22H2 for x64 (KB5071959)";

    [Fact]
    public void Same_update_id_later_success_recovers()
    {
        var failed = Failed(DefenderId, DefenderTitle, "2026-12-16 22:13:58");
        var history = new[] { Success(DefenderTitle, DefenderId, "2026-12-17 08:00:00", "KB2267602") };
        Assert.True(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Same_kb_later_success_recovers_when_ids_are_missing()
    {
        var failed = Failed("", DotNetTitle, "2026-12-16 22:13:58");
        var history = new[] { Success(DotNetTitle, "", "2026-12-18 09:00:00", "KB5066747") };
        Assert.True(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Same_title_later_success_recovers_when_no_kb_or_id()
    {
        var failed = Failed("", "Contoso App", "2026-12-16 22:13:58");
        var history = new[] { Success("Contoso App", "", "2026-12-18 09:00:00") };
        Assert.True(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Unrelated_success_does_not_recover()
    {
        var failed = Failed(DotNetId, DotNetTitle, "2026-12-16 22:13:58");
        var history = new[] { Success(OtherKbTitle, "33333333-aaaa-4bbb-8ccc-000000000003", "2026-12-18 09:00:00", "KB5071959") };
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Partial_recovery_keeps_the_failure()
    {
        var first = Failed(DotNetId, DotNetTitle, "2026-12-16 22:13:58");
        var second = Failed(DefenderId, DefenderTitle, "2026-12-16 22:14:10");
        var history = new[] { Success(DotNetTitle, DotNetId, "2026-12-18 09:00:00", "KB5066747") };
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([first, second], history));
    }

    [Fact]
    public void History_without_a_successful_row_keeps_the_failure()
    {
        var failed = Failed(DefenderId, DefenderTitle, "2026-12-16 22:13:58");
        var history = new[]
        {
            History(DefenderTitle, DefenderId, "2026-12-16 22:13:58", "Mislykket", "KB2267602"),
            History(DefenderTitle, DefenderId, "2026-12-17 08:00:00", "Fixed", "KB2267602")
        };
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], []));
    }

    [Fact]
    public void Later_newer_defender_signature_with_different_id_recovers()
    {
        var failed = Failed(DefenderId, DefenderTitle, "2026-12-16 18:40:32");
        var history = new[] { Success(OtherDefenderTitle, "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee", "2026-12-18 09:00:00", "KB2267602") };
        Assert.True(MaintenanceFailureRecovery.SameUpdate(failed, history[0]));
        Assert.True(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Later_newer_english_defender_signature_with_different_id_recovers()
    {
        var failed = Failed(DefenderId, EnglishDefenderTitle, "2026-12-16 18:40:32");
        var history = new[] { Success(EnglishNewerDefenderTitle, "ed89c9a1-5bbb-420e-bbc4-3277ddd674d8", "2026-12-22 07:53:40", "KB2267602") };
        Assert.True(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Later_newer_norwegian_intelligence_signature_with_different_id_recovers()
    {
        var failed = Failed(DefenderId, NorwegianIntelligenceTitle, "2026-12-16 18:40:32");
        var history = new[] { Success(NorwegianNewerIntelligenceTitle, "ed89c9a1-5bbb-420e-bbc4-3277ddd674d8", "2026-12-22 07:53:40", "KB2267602") };
        Assert.True(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Earlier_same_id_defender_success_does_not_recover()
    {
        var failed = Failed(DefenderId, DefenderTitle, "2026-12-16 18:40:32");
        var history = new[] { Success(DefenderTitle, DefenderId, "2026-12-16 18:36:13", "KB2267602") };
        Assert.True(MaintenanceFailureRecovery.SameUpdate(failed, history[0]));
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Earlier_newer_defender_signature_does_not_recover()
    {
        var failed = Failed(DefenderId, DefenderTitle, "2026-12-16 18:40:32");
        var history = new[] { Success(OtherDefenderTitle, "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee", "2026-12-16 18:36:13", "KB2267602") };
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Non_defender_failure_is_not_recovered_by_later_defender_success()
    {
        var failed = Failed(DotNetId, DotNetTitle, "2026-12-16 22:13:58");
        var history = new[] { Success(OtherDefenderTitle, "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee", "2026-12-18 09:00:00", "KB2267602") };
        Assert.False(MaintenanceFailureRecovery.SameUpdate(failed, history[0]));
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Later_older_or_same_defender_signature_does_not_recover()
    {
        var failed = Failed(DefenderId, OtherDefenderTitle, "2026-12-16 22:13:58");
        var older = new[] { Success(DefenderTitle, "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee", "2026-12-18 09:00:00", "KB2267602") };
        var same = new[] { Success(OtherDefenderTitle, "bbbbbbbb-cccc-4ddd-8eee-ffffffffffff", "2026-12-18 09:00:00", "KB2267602") };
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], older));
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], same));
    }

    [Fact]
    public void Later_defender_signature_of_a_different_product_does_not_recover()
    {
        var failed = Failed(DefenderId, DefenderTitle, "2026-12-16 18:40:32");
        var history = new[] { Success(ScepDefenderTitle, "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee", "2026-12-22 07:53:40", "KB2267602") };
        Assert.False(MaintenanceFailureRecovery.SameUpdate(failed, history[0]));
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Same_driver_title_with_different_update_ids_does_not_recover()
    {
        const string driverTitle = "INTEL - System - 10/3/2016 12:00:00 AM - 10.1.1.38";
        var failed = Failed("11111111-aaaa-4bbb-8ccc-000000000001", driverTitle, "2026-12-16 22:13:58");
        var history = new[] { Success(driverTitle, "11111111-aaaa-4bbb-8ccc-000000000099", "2026-12-18 09:00:00") };
        Assert.False(MaintenanceFailureRecovery.SameUpdate(failed, history[0]));
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Same_defender_signature_later_success_recovers()
    {
        var failed = Failed("", DefenderTitle, "2026-12-16 22:13:58");
        var history = new[] { Success(DefenderTitle, "", "2026-12-18 09:00:00", "KB2267602") };
        Assert.True(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Earlier_success_does_not_clear_a_later_failure()
    {
        var failed = Failed(DotNetId, DotNetTitle, "2026-12-16 22:13:58");
        var history = new[] { Success(DotNetTitle, DotNetId, "2026-12-01 09:00:00", "KB5066747") };
        Assert.False(MaintenanceFailureRecovery.AllFailedUpdatesSucceeded([failed], history));
    }

    [Fact]
    public void Completed_run_recovers_only_when_every_failed_update_succeeded()
    {
        var state = new UnattendedUntilClearState
        {
            Phase = "complete",
            CompletedAt = DateTime.Parse("2026-12-16 22:13:58", CultureInfo.InvariantCulture),
            Failed =
            [
                Failed(DefenderId, DefenderTitle, "2026-12-16 22:13:58")
            ]
        };
        var recovered = new[] { Success(DefenderTitle, DefenderId, "2026-12-17 08:00:00", "KB2267602") };
        Assert.True(MaintenanceFailureRecovery.RecoveredByHistory(state, recovered));

        var laterNewer = new[] { Success(OtherDefenderTitle, "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee", "2026-12-22 07:53:40", "KB2267602") };
        Assert.True(MaintenanceFailureRecovery.RecoveredByHistory(state, laterNewer));

        state.Phase = "stopped";
        Assert.False(MaintenanceFailureRecovery.RecoveredByHistory(state, recovered));

        state.Phase = "complete";
        state.Failed.Clear();
        Assert.False(MaintenanceFailureRecovery.RecoveredByHistory(state, recovered));
    }

    [Fact]
    public void Recovered_outcome_is_kept_when_the_next_run_is_armed()
    {
        var state = new UnattendedUntilClearState
        {
            Phase = "complete",
            CompletedAt = DateTime.Parse("2026-12-16 22:13:58", CultureInfo.InvariantCulture),
            Failed =
            [
                Failed(DefenderId, DefenderTitle, "2026-12-16 22:13:58")
            ]
        };
        var recovered = new[] { Success(DefenderTitle, DefenderId, "2026-12-17 08:00:00", "KB2267602") };
        Assert.True(UnattendedUntilClear.LastFinishedFailed(state));
        Assert.True(MaintenanceFailureRecovery.RecoveredByHistory(state, recovered));

        state.Recovered = true;
        Assert.False(UnattendedUntilClear.LastFinishedFailed(state));

        var armed = new UnattendedUntilClearState
        {
            PreviousRunFailed = UnattendedUntilClear.LastFinishedFailed(state),
            Active = true,
            Phase = "armed",
            CompletedAt = null,
            Failed = []
        };
        Assert.False(armed.PreviousRunFailed);
        Assert.False(UnattendedUntilClear.LastFinishedFailed(armed));
        Assert.False(MaintenanceFailureRecovery.RecoveredByHistory(armed, recovered));
    }

    [Fact]
    public void Recovered_status_uses_the_successful_maintenance_section()
    {
        var now = new DateTime(2026, 12, 21, 15, 18, 0);
        var completed = new DateTime(2026, 12, 16, 22, 13, 58);
        var snap = new ResultsStatusSnapshot
        {
            Now = now,
            BootedAt = now.AddHours(-1),
            MaintenanceStateAvailable = true,
            LastMaintenanceFailed = false,
            LastMaintenanceCompletedAt = completed,
            Schedule = new ReminderSchedule { Language = "no", DateFormat = "text", Use24HourClock = true }
        };

        var section = ResultsStatusPresentation.LastMaintenance(snap, key => AppLanguage.ForLanguage(key, "no"),
            (key, args) => AppLanguage.FormatLanguage(key, "no", args));
        Assert.Equal("Vellykket", section.Primary);
        Assert.Equal(StatusTone.Success, section.Tone);
        Assert.Equal(StatusIconKind.CheckCircle, section.Icon);
        Assert.False(section.ExplainsProblem);
        Assert.DoesNotContain("Mislykket", section.Primary);
        Assert.DoesNotContain("kunne ikke installeres", section.ToolTip);
        Assert.Contains("Siste vedlikehold:", section.ToolTip);
    }

    private static UnattendedRunItem Failed(string id, string title, string at) => new()
    {
        Id = id,
        Title = title,
        Source = "Critical",
        Detail = "Failed",
        At = DateTime.Parse(at, CultureInfo.InvariantCulture)
    };

    private static UpdateEntry Success(string title, string updateId, string date, string kb = "") =>
        History(title, updateId, date, "Vellykket", kb);

    private static UpdateEntry History(string title, string updateId, string date, string status, string kb = "") => new()
    {
        Title = title,
        UpdateId = updateId,
        KB = kb,
        Status = status,
        Date = date,
        Source = "WUA-historikk"
    };
}
