using System;
using System.Collections.Generic;
using System.Globalization;

namespace UpdateExpress.Services;

internal enum StatusTone
{
    Accent,
    Success,
    Warning,
    Error,
    Neutral
}

internal enum StatusIconKind
{
    Refresh,
    Clock,
    CheckCircle,
    CalendarClock,
    History,
    Power,
    Spinner,
    ErrorCircle,
    WarningTriangle,
    WarningCircle,
    Information
}

internal sealed class StatusSectionModel
{
    public string Label { get; init; } = "";
    public string Primary { get; init; } = "";
    public string Secondary { get; init; } = "";
    public string ToolTip { get; init; } = "";
    public StatusTone Tone { get; init; }
    public StatusIconKind Icon { get; init; }
    public bool Animate { get; init; }
    /// <summary>True when the section shows an error or failure and the tooltip is the recorded explanation.</summary>
    public bool ExplainsProblem { get; init; }
    /// <summary>True only when Planned restart shows that Windows requires a restart.</summary>
    public bool OffersRestart { get; init; }
}

internal sealed class MaintenanceFailureRecord
{
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
}

internal sealed class ResultsStatusSnapshot
{
    public DateTime Now { get; init; }
    public DateTime BootedAt { get; init; }
    public DateTime? LastSuccessfulScan { get; init; }
    public bool UserScanRunning { get; init; }
    public bool MonitorStatusAvailable { get; init; }
    public string? MonitorState { get; init; }
    public DateTime? MonitorLastCompleted { get; init; }
    public DateTime MonitorNextScheduled { get; init; }
    public string? MonitorError { get; init; }
    /// <summary>Last write time of monitor-status.json, used to order a later manual success against a stored monitor failure.</summary>
    public DateTime? MonitorStatusWrittenAt { get; init; }
    public bool MaintenanceStateAvailable { get; init; }
    public bool MaintenanceActive { get; init; }
    public string? MaintenancePhase { get; init; }
    public bool? LastMaintenanceFailed { get; init; }
    public DateTime? LastMaintenanceCompletedAt { get; init; }
    /// <summary>Recorded stop or completion text from the maintenance ledger. Presentation only.</summary>
    public string? MaintenanceMessage { get; init; }
    /// <summary>Failed items still stored on the last finished maintenance run.</summary>
    public MaintenanceFailureRecord[] MaintenanceFailures { get; init; } = [];
    public bool PolicyAvailable { get; init; }
    public bool WindowsAutomationEnabled { get; init; }
    public bool CriticalOrGeneralEnabled { get; init; }
    public int InstallDaysMask { get; init; }
    public string InstallTime { get; init; } = "";
    public DateTime? NextInstallAt { get; init; }
    public bool PendingRebootReadFailed { get; init; }
    public bool PendingRebootPresent { get; init; }
    public bool PendingRebootCancelled { get; init; }
    public DateTime? PendingRebootAt { get; init; }
    /// <summary>Reason stored with the pending restart, when one was recorded.</summary>
    public string? PendingRebootReason { get; init; }
    public string? PendingRebootSource { get; init; }
    public bool WindowsRebootPending { get; init; }
    /// <summary>Windows Update RebootRequired flag, when that indicator was read.</summary>
    public bool WindowsUpdateRebootRequired { get; init; }
    /// <summary>Component Based Servicing RebootPending flag, when that indicator was read.</summary>
    public bool ServicingRebootPending { get; init; }
    /// <summary>PendingFileRenameOperations is present, when that indicator was read.</summary>
    public bool PendingFileRenameOperations { get; init; }
    /// <summary>Updates or installs the app already recorded as needing a restart.</summary>
    public RestartCauseRecord[] RecordedRestartCauses { get; init; } = [];
    public bool RestartCountdownVisible { get; init; }
    public ReminderSchedule Schedule { get; init; } = new();
}

/// <summary>Presentation rules for the Updates status panel. Reads no engine state.</summary>
internal static class ResultsStatusPresentation
{
    /// <summary>
    /// Readable floor for one section, including icon, gap, and horizontal margin.
    /// Six columns are used only when each section is at least this wide.
    /// </summary>
    internal const double MinSectionSlot = 160;
    /// <summary>Icon, icon gap, section margins, and a small rounding pad around the text.</summary>
    internal const double SectionTextChrome = 48;
    internal const double SectionGap = 0;

    /// <summary>Section width needed so the longest current word can wrap on spaces.</summary>
    internal static double SectionSlot(double longestWordWidth)
    {
        double measured = longestWordWidth > 0
            ? Math.Ceiling(longestWordWidth) + SectionTextChrome
            : 0;
        return Math.Max(MinSectionSlot, measured);
    }

    internal static int ColumnCount(double availableWidth, double minSectionWidth, double gap = SectionGap)
    {
        if (availableWidth <= 0 || minSectionWidth <= 0)
            return 6;
        if (Fits(6)) return 6;
        if (Fits(3)) return 3;
        return 2;

        bool Fits(int columns) =>
            columns * minSectionWidth + (columns - 1) * gap <= availableWidth + 0.5;
    }

    internal static DateTime ToLocal(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;

    internal static string FormatClock(DateTime value, ReminderSchedule schedule)
    {
        DateTime local = ToLocal(value);
        return schedule.Use24HourClock
            ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("h:mm tt", CultureInfo.GetCultureInfo("en-US"));
    }

    internal static string FormatDate(DateTime value, ReminderSchedule schedule)
    {
        DateTime local = ToLocal(value);
        var culture = string.Equals(schedule.Language, "no", StringComparison.OrdinalIgnoreCase)
            ? CultureInfo.GetCultureInfo("nb-NO")
            : CultureInfo.GetCultureInfo("en-US");
        return (schedule.DateFormat ?? "text").Trim().ToLowerInvariant() switch
        {
            "dmy" => local.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
            "iso" => local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "mdy" => local.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture),
            _ => local.ToString("dd MMM yyyy", culture)
        };
    }

    internal static string FormatDateTime(DateTime value, ReminderSchedule schedule, bool seconds = false)
    {
        DateTime local = ToLocal(value);
        string clock = schedule.Use24HourClock
            ? local.ToString(seconds ? "HH:mm:ss" : "HH:mm", CultureInfo.InvariantCulture)
            : local.ToString(seconds ? "h:mm:ss tt" : "h:mm tt", CultureInfo.GetCultureInfo("en-US"));
        return FormatDate(local, schedule) + " " + clock;
    }

    internal static string RelativeDate(DateTime value, DateTime now, ReminderSchedule schedule, Func<string, string> t)
    {
        int days = (ToLocal(value).Date - now.Date).Days;
        return days switch
        {
            0 => t("Today"),
            -1 => t("Yesterday"),
            1 => t("Tomorrow"),
            _ => FormatDate(value, schedule)
        };
    }

    internal static StatusSectionModel[] Build(ResultsStatusSnapshot snap, Func<string, string> t, Func<string, object[], string> tf)
    {
        return
        [
            LastUpdateCheck(snap, t, tf),
            NextUpdateCheck(snap, t, tf),
            LastMaintenance(snap, t, tf),
            NextInstallWindow(snap, t, tf),
            LastRestart(snap, t, tf),
            PlannedRestart(snap, t, tf)
        ];
    }

    internal static StatusSectionModel LastUpdateCheck(ResultsStatusSnapshot snap, Func<string, string> t, Func<string, object[], string> tf)
    {
        string label = t("Last update check");
        // Monitor last-completed is a real check time only while monitor status is available.
        // A missing monitor file must not present a leftover timestamp as a healthy check.
        DateTime? lastAt = snap.LastSuccessfulScan
            ?? (snap.MonitorStatusAvailable ? snap.MonitorLastCompleted : null);
        bool checking = snap.UserScanRunning
            || string.Equals(snap.MonitorState, "scanning", StringComparison.OrdinalIgnoreCase);
        bool monitorFailed = string.Equals(snap.MonitorState, "failed", StringComparison.OrdinalIgnoreCase);
        bool newerManualSuccess = snap.LastSuccessfulScan is DateTime manual
            && snap.MonitorStatusWrittenAt is DateTime written
            && ToLocal(manual) > ToLocal(written);
        // A later manual check does not rewrite monitor-status.json. Keep Check failed
        // only while that monitor failure is still the newest known outcome.
        bool failed = monitorFailed && !newerManualSuccess;
        bool overdue = !checking && !failed
            && snap.MonitorStatusAvailable
            && snap.MonitorNextScheduled != default
            && snap.Now > snap.MonitorNextScheduled
            && (lastAt is null || ToLocal(lastAt.Value) < snap.MonitorNextScheduled);

        if (checking)
        {
            return Section(label, t("Checking"),
                lastAt is DateTime known ? RelativeDate(known, snap.Now, snap.Schedule, t) : "",
                lastAt is DateTime tip
                    ? tf("Last successful update check: {0}", [FormatDateTime(tip, snap.Schedule, seconds: true)])
                    : t("Checking"),
                StatusTone.Accent, StatusIconKind.Spinner, animate: true);
        }

        if (failed)
        {
            string tip = FailureExplanation(
                string.IsNullOrWhiteSpace(snap.MonitorError) ? null : tf("Check failed: {0}", [snap.MonitorError.Trim()]),
                t);
            return Section(label, t("Check failed"),
                lastAt is DateTime known ? RelativeDate(known, snap.Now, snap.Schedule, t) : t("Not available"),
                tip, StatusTone.Error, StatusIconKind.ErrorCircle, explainsProblem: true);
        }

        if (overdue)
        {
            string overdueTip = FailureExplanation(
                OverdueCheckReason(snap, lastAt, tf),
                t);
            return Section(label, t("Check overdue"),
                lastAt is DateTime known ? FormatClock(known, snap.Schedule) : t("Not yet checked"),
                overdueTip, StatusTone.Warning, StatusIconKind.WarningTriangle, explainsProblem: true);
        }

        if (lastAt is DateTime at)
        {
            return Section(label, FormatClock(at, snap.Schedule),
                RelativeDate(at, snap.Now, snap.Schedule, t),
                tf("Last successful update check: {0}", [FormatDateTime(at, snap.Schedule, seconds: true)]),
                StatusTone.Accent, StatusIconKind.Refresh);
        }

        if (!snap.MonitorStatusAvailable && snap.LastSuccessfulScan is null)
        {
            return Section(label, t("Not yet checked"), "",
                t("Not yet checked"), StatusTone.Neutral, StatusIconKind.Information);
        }

        return Section(label, t("Not yet checked"), "",
            t("Not yet checked"), StatusTone.Neutral, StatusIconKind.Information);
    }

    internal static StatusSectionModel NextUpdateCheck(ResultsStatusSnapshot snap, Func<string, string> t, Func<string, object[], string> tf)
    {
        string label = t("Next update check");
        if (!snap.MonitorStatusAvailable)
        {
            return Section(label, t("Not available"), "",
                t("Not available"), StatusTone.Neutral, StatusIconKind.Information);
        }

        if (snap.MonitorNextScheduled == default)
        {
            return Section(label, t("Not scheduled"), "",
                t("Not scheduled"), StatusTone.Neutral, StatusIconKind.Clock);
        }

        DateTime next = snap.MonitorNextScheduled;
        bool overdue = snap.Now > next
            && !string.Equals(snap.MonitorState, "scanning", StringComparison.OrdinalIgnoreCase)
            && !snap.UserScanRunning;
        string nextTip = overdue
            ? FailureExplanation(tf("The next update check was scheduled for {0}.", [FormatDateTime(next, snap.Schedule, seconds: true)]), t)
            : tf("Next update check: {0}", [FormatDateTime(next, snap.Schedule, seconds: true)]);
        return Section(label, FormatClock(next, snap.Schedule),
            RelativeDate(next, snap.Now, snap.Schedule, t),
            nextTip,
            overdue ? StatusTone.Warning : StatusTone.Accent,
            overdue ? StatusIconKind.WarningTriangle : StatusIconKind.Clock,
            explainsProblem: overdue);
    }

    internal static StatusSectionModel LastMaintenance(ResultsStatusSnapshot snap, Func<string, string> t, Func<string, object[], string> tf)
    {
        string label = t("Last maintenance");
        if (!snap.MaintenanceStateAvailable)
        {
            return Section(label, t("Not available"), "",
                t("Not available"), StatusTone.Neutral, StatusIconKind.Information);
        }

        string phase = snap.MaintenancePhase ?? "";
        bool inProgress = snap.MaintenanceActive
            && phase is "installing" or "clearing" or "reboot";
        if (inProgress)
        {
            return Section(label, t("In progress"), "",
                t("In progress"), StatusTone.Accent, StatusIconKind.Spinner, animate: true);
        }

        if (snap.LastMaintenanceFailed is true)
        {
            string secondary = snap.LastMaintenanceCompletedAt is DateTime at
                ? RelativeDate(at, snap.Now, snap.Schedule, t)
                : "";
            string tip = MaintenanceFailureExplanation(MaintenanceFailureReason(snap, t, tf), t);
            return Section(label, t("Failed"), secondary, tip, StatusTone.Error, StatusIconKind.ErrorCircle, explainsProblem: true);
        }

        if (snap.LastMaintenanceFailed is false)
        {
            string secondary = snap.LastMaintenanceCompletedAt is DateTime at
                ? RelativeDate(at, snap.Now, snap.Schedule, t)
                : t("Completed");
            string tip = snap.LastMaintenanceCompletedAt is DateTime tipAt
                ? tf("Last maintenance: {0}", [FormatDateTime(tipAt, snap.Schedule, seconds: true)])
                : t("Successful");
            return Section(label, t("Successful"), secondary, tip, StatusTone.Success, StatusIconKind.CheckCircle);
        }

        if (snap.MaintenanceActive && string.Equals(phase, "armed", StringComparison.OrdinalIgnoreCase))
        {
            return Section(label, t("Scheduled"), "",
                t("Scheduled"), StatusTone.Accent, StatusIconKind.CalendarClock);
        }

        return Section(label, t("Never"), "",
            t("Never"), StatusTone.Neutral, StatusIconKind.Information);
    }

    internal static StatusSectionModel NextInstallWindow(ResultsStatusSnapshot snap, Func<string, string> t, Func<string, object[], string> tf)
    {
        string label = t("Next install window");
        if (!snap.PolicyAvailable)
        {
            return Section(label, t("Not available"), "",
                t("Not available"), StatusTone.Neutral, StatusIconKind.Information);
        }

        if (!snap.WindowsAutomationEnabled || !snap.CriticalOrGeneralEnabled)
        {
            return Section(label, t("Disabled"), "",
                t("Disabled"), StatusTone.Neutral, StatusIconKind.Information);
        }

        if (snap.NextInstallAt is not DateTime at)
        {
            return Section(label, t("Not scheduled"), "",
                t("Not scheduled"), StatusTone.Neutral, StatusIconKind.CalendarClock);
        }

        string relative = RelativeDate(at, snap.Now, snap.Schedule, t);
        string secondary = relative + " · " + t("Scheduled");
        return Section(label, FormatClock(at, snap.Schedule), secondary,
            tf("Next install window: {0}", [FormatDateTime(at, snap.Schedule, seconds: true)])
            + "\n" + t("The next install window follows the installation schedule. Postponing a restart countdown does not change it."),
            StatusTone.Accent, StatusIconKind.CalendarClock);
    }

    internal static StatusSectionModel LastRestart(ResultsStatusSnapshot snap, Func<string, string> t, Func<string, object[], string> tf)
    {
        string label = t("Last restart");
        DateTime at = snap.BootedAt;
        return Section(label, FormatClock(at, snap.Schedule),
            RelativeDate(at, snap.Now, snap.Schedule, t),
            tf("Last restart: {0}", [FormatDateTime(at, snap.Schedule, seconds: true)]),
            StatusTone.Neutral, StatusIconKind.History);
    }

    internal static StatusSectionModel PlannedRestart(ResultsStatusSnapshot snap, Func<string, string> t, Func<string, object[], string> tf)
    {
        string label = t("Planned restart");
        if (snap.PendingRebootReadFailed)
        {
            return Section(label, t("Not available"), "",
                t("Not available"), StatusTone.Neutral, StatusIconKind.Information);
        }

        bool pendingArmed = snap.PendingRebootPresent && !snap.PendingRebootCancelled && snap.PendingRebootAt is DateTime;
        // Unattended phase "reboot" can mean waiting for a restart, including when auto-reboot
        // is off or a countdown was postponed. Only a visible countdown is an active restart.
        if (snap.RestartCountdownVisible)
        {
            string secondary = pendingArmed && snap.PendingRebootAt is DateTime when
                ? FormatClock(when, snap.Schedule)
                : "";
            string tip = pendingArmed && snap.PendingRebootAt is DateTime tipAt
                ? tf("Planned restart: {0}", [FormatDateTime(tipAt, snap.Schedule, seconds: true)])
                : t("Restart in progress");
            return Section(label, t("Restart in progress"), secondary, tip,
                StatusTone.Accent, StatusIconKind.Spinner, animate: true);
        }

        if (pendingArmed && snap.PendingRebootAt is DateTime planned)
        {
            if (planned < snap.Now.AddMinutes(-2))
            {
                return Section(label, t("Restart overdue"),
                    RelativeDate(planned, snap.Now, snap.Schedule, t),
                    FailureExplanation(RestartOverdueReason(snap, planned, tf), t),
                    StatusTone.Error, StatusIconKind.WarningCircle, explainsProblem: true);
            }

            string relative = RelativeDate(planned, snap.Now, snap.Schedule, t);
            return Section(label, FormatClock(planned, snap.Schedule),
                relative + " · " + t("Scheduled"),
                tf("Planned restart: {0}", [FormatDateTime(planned, snap.Schedule, seconds: true)])
                + "\n" + t("Planned restart fills only when a reboot is armed. Updates that do not need a reboot use only the install window."),
                StatusTone.Accent, StatusIconKind.CalendarClock);
        }

        if (snap.WindowsRebootPending)
        {
            return Section(label, t("Restart required"), "",
                FailureExplanation(RestartRequiredReason(snap, t, tf), t),
                StatusTone.Warning, StatusIconKind.WarningTriangle, explainsProblem: true, offersRestart: true);
        }

        return Section(label, t("Not scheduled"), "",
            t("Not scheduled"), StatusTone.Neutral, StatusIconKind.Power);
    }

    internal static string ToneBrushKey(StatusTone tone) => tone switch
    {
        StatusTone.Success => "StatusSuccessBrush",
        StatusTone.Warning => "StatusWarningBrush",
        StatusTone.Error => "StatusErrorBrush",
        StatusTone.Neutral => "StatusNeutralBrush",
        _ => "StatusAccentBrush"
    };

    private static string FailureExplanation(string? recorded, Func<string, string> t) =>
        string.IsNullOrWhiteSpace(recorded)
            ? t("The failure was recorded, but no further reason is available.")
            : recorded.Trim();

    private static string MaintenanceFailureExplanation(string? recorded, Func<string, string> t) =>
        string.IsNullOrWhiteSpace(recorded)
            ? t("The update failed. No further explanation is available.")
            : recorded.Trim();

    private static string? OverdueCheckReason(
        ResultsStatusSnapshot snap, DateTime? lastAt, Func<string, object[], string> tf)
    {
        if (snap.MonitorNextScheduled == default) return null;
        string due = tf("The next update check was scheduled for {0}.",
            [FormatDateTime(snap.MonitorNextScheduled, snap.Schedule, seconds: true)]);
        if (lastAt is DateTime known)
            return due + "\n" + tf("Last successful update check: {0}", [FormatDateTime(known, snap.Schedule, seconds: true)]);
        return due;
    }

    private static string? MaintenanceFailureReason(
        ResultsStatusSnapshot snap, Func<string, string> t, Func<string, object[], string> tf)
    {
        var causes = new List<string>();
        // A newly armed run clears Failed and Message. PreviousRunFailed then has no stored detail.
        bool currentLedger = snap.LastMaintenanceCompletedAt is not null;
        if (currentLedger)
        {
            foreach (var item in snap.MaintenanceFailures)
            {
                string title = MaintenanceFailureCopy.DisplayName(item.Title, item.Detail, tf);
                string? reason = MaintenanceFailureCopy.SimpleReason(item.Detail, t);
                if (title.Length == 0 && reason is null) continue;
                causes.Add(DescribeFailure(title, reason, t, tf));
            }

            string message = (snap.MaintenanceMessage ?? "").Trim();
            if (message.Length > 0
                && string.Equals(snap.MaintenancePhase, "stopped", StringComparison.OrdinalIgnoreCase))
            {
                string? reason = MaintenanceFailureCopy.SimpleReason(message, t);
                if (reason is not null && !causes.Contains(reason))
                    causes.Add(reason);
            }
        }

        var lines = new List<string>();
        if (snap.LastMaintenanceCompletedAt is DateTime at)
            lines.Add(tf("Last maintenance: {0}", [FormatDateTime(at, snap.Schedule, seconds: true)]));

        if (causes.Count == 0)
        {
            if (lines.Count == 0) return null;
            lines.Add(t("The update failed. No further explanation is available."));
            return string.Join("\n", lines);
        }

        lines.AddRange(causes);
        return string.Join("\n", lines);
    }

    private static string DescribeFailure(
        string title, string? reason, Func<string, string> t, Func<string, object[], string> tf)
    {
        if (title.Length == 0)
        {
            return reason
                ?? t("The update failed. No further explanation is available.");
        }

        if (reason is null)
            return tf("{0} failed. No further explanation is available.", [title]);

        return tf("{0} could not be installed.", [title]) + " " + reason;
    }

    private static string? RestartOverdueReason(
        ResultsStatusSnapshot snap, DateTime planned, Func<string, object[], string> tf)
    {
        string line = tf("Planned restart: {0}", [FormatDateTime(planned, snap.Schedule, seconds: true)]);
        string reason = (snap.PendingRebootReason ?? "").Trim();
        return reason.Length == 0 ? line : line + "\n" + reason;
    }

    private static string? RestartRequiredReason(
        ResultsStatusSnapshot snap, Func<string, string> t, Func<string, object[], string> tf)
    {
        // WindowsRebootPending is the recorded Windows restart flag. Extra lines use only
        // Windows indicators and update names the app already stored.
        if (!snap.WindowsRebootPending) return null;

        var lines = new List<string> { t("Windows reports a pending restart.") };
        if (snap.WindowsUpdateRebootRequired)
            lines.Add(t("Windows Update installed something that needs a restart."));
        if (snap.ServicingRebootPending)
            lines.Add(t("Windows servicing is waiting for a restart."));
        if (snap.PendingFileRenameOperations)
            lines.Add(t("Windows is waiting to replace or remove files at the next restart."));

        foreach (var cause in snap.RecordedRestartCauses)
        {
            string name = MaintenanceFailureCopy.DisplayName(cause.Title, cause.Detail, tf);
            if (name.Length == 0) continue;
            string line = tf("A recorded install needs a restart: {0}.", [name]);
            if (!lines.Contains(line))
                lines.Add(line);
        }

        string reason = RecordedPendingReason(snap.PendingRebootReason, t);
        if (reason.Length > 0 && !lines.Contains(reason))
            lines.Add(reason);

        string source = RecordedPendingSource(snap.PendingRebootSource, snap.PendingRebootReason, t);
        if (source.Length > 0 && !lines.Contains(source))
            lines.Add(source);

        return string.Join("\n", lines);
    }

    private static string RecordedPendingReason(string? recorded, Func<string, string> t)
    {
        string reason = (recorded ?? "").Trim();
        if (reason.Length == 0) return "";
        // Known stored phrases go through the UI strings. Anything else stays as recorded.
        if (reason.Equals("Deferred until outside active hours.", StringComparison.OrdinalIgnoreCase))
            return t("The restart was deferred until outside active hours.");
        if (reason.Equals("Confirmed maintenance reminder.", StringComparison.OrdinalIgnoreCase)
            || reason.Equals("Bekreftet vedlikeholdspåminnelse.", StringComparison.OrdinalIgnoreCase))
            return t("Confirmed maintenance reminder.");
        if (reason.Equals("Restart notice counting down.", StringComparison.OrdinalIgnoreCase))
            return t("A restart countdown is already scheduled.");
        return reason;
    }

    private static string RecordedPendingSource(string? recorded, string? reason, Func<string, string> t)
    {
        string source = (recorded ?? "").Trim();
        if (source.Length == 0) return "";
        string storedReason = (reason ?? "").Trim();
        if (source.Equals("reminder", StringComparison.OrdinalIgnoreCase))
        {
            if (storedReason.Equals("Confirmed maintenance reminder.", StringComparison.OrdinalIgnoreCase)
                || storedReason.Equals("Bekreftet vedlikeholdspåminnelse.", StringComparison.OrdinalIgnoreCase))
                return "";
            return t("Update Express recorded this restart from a confirmed maintenance reminder.");
        }
        return tfSource(source, t);
    }

    private static string tfSource(string source, Func<string, string> t) =>
        t("Update Express recorded this restart from:") + " " + source;

    private static StatusSectionModel Section(
        string label, string primary, string secondary, string tip,
        StatusTone tone, StatusIconKind icon, bool animate = false, bool explainsProblem = false, bool offersRestart = false) => new()
    {
        Label = label,
        Primary = string.IsNullOrWhiteSpace(primary) ? label : primary,
        Secondary = secondary ?? "",
        ToolTip = tip,
        Tone = tone,
        Icon = icon,
        Animate = animate,
        ExplainsProblem = explainsProblem,
        OffersRestart = offersRestart
    };
}
