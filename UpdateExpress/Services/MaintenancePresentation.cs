using System.Linq;

namespace UpdateExpress.Services;

/// <summary>
/// Display rules for the maintenance page. Applying a profile only changes a copy of the policy.
/// Nothing here writes configuration or starts an install.
/// </summary>
internal static class MaintenancePresentation
{
    internal readonly record struct IntervalChoice(int Minutes, string English, string Norwegian);

    internal static readonly IntervalChoice[] Intervals =
    [
        new(15, "15 minutes", "15 minutter"),
        new(30, "30 minutes", "30 minutter"),
        new(60, "1 hour", "1 time"),
        new(120, "2 hours", "2 timer"),
        new(240, "4 hours", "4 timer"),
        new(360, "6 hours", "6 timer"),
        new(720, "12 hours", "12 timer"),
        new(1440, "24 hours", "24 timer"),
        new(2880, "2 days", "2 dager"),
        new(10080, "7 days", "7 dager"),
        new(20160, "14 days", "14 dager")
    ];

    internal static readonly int[] CountdownSeconds = [60, 300, 600, 900, 1800];

    internal static IReadOnlyList<IntervalChoice> ForMinimum(int minimumMinutes) =>
        Intervals.Where(choice => choice.Minutes >= minimumMinutes).ToArray();

    internal static string IntervalLabel(int minutes, bool norwegian)
    {
        foreach (var choice in Intervals)
        {
            if (choice.Minutes == minutes)
                return norwegian ? choice.Norwegian : choice.English;
        }
        return norwegian ? minutes + " minutter" : minutes + " minutes";
    }

    internal static string CountdownLabel(int seconds, bool norwegian)
    {
        int minutes = Math.Max(1, seconds / 60);
        return norwegian ? minutes + (minutes == 1 ? " minutt" : " minutter") : minutes + (minutes == 1 ? " minute" : " minutes");
    }

    /// <summary>True when the install clock falls inside the active working window. A window with equal start and end is not an active period.</summary>
    internal static bool InstallsDuringActiveHours(int installHour, int activeStart, int activeEnd)
    {
        installHour = Math.Clamp(installHour, 0, 23);
        activeStart = Math.Clamp(activeStart, 0, 23);
        activeEnd = Math.Clamp(activeEnd, 0, 23);
        if (activeStart == activeEnd) return false;
        if (activeStart < activeEnd)
            return installHour >= activeStart && installHour < activeEnd;
        return installHour >= activeStart || installHour < activeEnd;
    }

    internal static bool TryInstallHour(string? hhmm, out int hour)
    {
        hour = 0;
        if (!TimeSpan.TryParseExact((hhmm ?? "").Trim(), @"hh\:mm", System.Globalization.CultureInfo.InvariantCulture, out var at))
            return false;
        if (at < TimeSpan.Zero || at >= TimeSpan.FromDays(1)) return false;
        hour = at.Hours;
        return true;
    }

    internal static string RestartWindow(bool rebootEnabled, string? mode, int start, int end, bool norwegian)
    {
        start = Math.Clamp(start, 0, 23);
        end = Math.Clamp(end, 0, 23);
        if (!rebootEnabled)
            return norwegian
                ? "Omstart skjer bare når noen velger den."
                : "Restart happens only when someone chooses it.";
        if (string.Equals(mode, "outsideActiveHours", StringComparison.OrdinalIgnoreCase))
            return norwegian
                ? $"Automatisk omstart er tillatt utenom {start:00}:00–{end:00}:00."
                : $"Automatic restart is allowed outside {start:00}:00–{end:00}:00.";
        return norwegian
            ? "Omstart spør alltid først. Arbeidstiden brukes ikke til å starte den."
            : "Restart always asks first. Working hours do not start it.";
    }

    internal static string ModeLabel(string? mode, bool norwegian) => mode switch
    {
        "autoInstall" => norwegian ? "Automatisk installasjon" : "Automatic installation",
        "downloadAndPrompt" => norwegian ? "Last ned og spør" : "Download and ask",
        "checkOnly" => norwegian ? "Bare søk" : "Check only",
        _ => norwegian ? "Manuelt" : "Manual"
    };

    /// <summary>Fills a copy. The caller reviews it and saves only after an explicit confirmation.</summary>
    internal static UpdatePolicy ProposeProfile(UpdatePolicy current, string profile)
    {
        var draft = Clone(current);
        switch ((profile ?? "").Trim().ToLowerInvariant())
        {
            case "business":
                draft.SetupProfile = "business";
                draft.InstallDaysMask = 0b0011111;
                draft.InstallTime = "18:00";
                draft.WindowsAutomation.AutoReboot.ActiveHoursStart = 8;
                draft.WindowsAutomation.AutoReboot.ActiveHoursEnd = 17;
                draft.WindowsAutomation.AutoReboot.Enabled = true;
                draft.WindowsAutomation.AutoReboot.Mode = "confirm";
                draft.WindowsAutomation.Enabled = true;
                draft.WindowsAutomation.Defender.Enabled = true;
                draft.WindowsAutomation.Critical.Enabled = true;
                draft.WindowsAutomation.General.Enabled = true;
                draft.AutomaticDrivers = true;
                draft.AutomaticApplications = true;
                draft.AllowInstallDuringActiveHours = false;
                break;
            case "healthcare":
            case "mission-critical":
                draft.SetupProfile = "healthcare";
                draft.InstallDaysMask = 0b0011111;
                draft.InstallTime = "02:00";
                draft.WindowsAutomation.AutoReboot.ActiveHoursStart = 7;
                draft.WindowsAutomation.AutoReboot.ActiveHoursEnd = 19;
                draft.WindowsAutomation.AutoReboot.Enabled = false;
                draft.WindowsAutomation.AutoReboot.Mode = "confirm";
                draft.WindowsAutomation.NeverAutoReboot = true;
                draft.WindowsAutomation.Enabled = true;
                draft.WindowsAutomation.Defender.Enabled = true;
                draft.WindowsAutomation.Critical.Enabled = true;
                draft.WindowsAutomation.General.Enabled = true;
                draft.AutomaticDrivers = false;
                draft.AutomaticApplications = false;
                draft.AutomaticFirmware = false;
                draft.AllowInstallDuringActiveHours = false;
                break;
            case "personal":
                draft.SetupProfile = "personal";
                draft.InstallDaysMask = MaintenanceSetup.AllDaysMask;
                draft.InstallTime = "20:00";
                draft.WindowsAutomation.AutoReboot.ActiveHoursStart = 8;
                draft.WindowsAutomation.AutoReboot.ActiveHoursEnd = 22;
                draft.WindowsAutomation.AutoReboot.Enabled = true;
                draft.WindowsAutomation.AutoReboot.Mode = "confirm";
                draft.WindowsAutomation.Enabled = true;
                draft.WindowsAutomation.Defender.Enabled = true;
                draft.WindowsAutomation.Critical.Enabled = true;
                draft.WindowsAutomation.General.Enabled = true;
                draft.AutomaticDrivers = true;
                draft.AutomaticApplications = true;
                draft.AllowInstallDuringActiveHours = false;
                break;
            default:
                draft.SetupProfile = string.IsNullOrWhiteSpace(current.SetupProfile) ? "custom" : current.SetupProfile;
                break;
        }
        draft.AutomaticFirmware = false;
        draft.Normalize();
        return draft;
    }

    internal static IReadOnlyList<string> DescribeChanges(UpdatePolicy before, UpdatePolicy after, bool norwegian)
    {
        var lines = new List<string>();
        void Add(string english, string norwegianText, bool changed)
        {
            if (changed) lines.Add(norwegian ? norwegianText : english);
        }
        Add("Install days change.", "Installasjonsdager endres.", before.InstallDaysMask != after.InstallDaysMask);
        Add("Install time changes to " + after.InstallTime + ".", "Installasjonstid endres til " + after.InstallTime + ".",
            !string.Equals(before.InstallTime, after.InstallTime, StringComparison.Ordinal));
        Add("Working hours change.", "Arbeidstid endres.",
            before.WindowsAutomation.AutoReboot.ActiveHoursStart != after.WindowsAutomation.AutoReboot.ActiveHoursStart ||
            before.WindowsAutomation.AutoReboot.ActiveHoursEnd != after.WindowsAutomation.AutoReboot.ActiveHoursEnd);
        Add("Restart permission changes. Automatic restart stays off unless the draft says otherwise.",
            "Omstartstillatelse endres. Automatisk omstart forblir av når utkastet sier det.",
            before.WindowsAutomation.AutoReboot.Enabled != after.WindowsAutomation.AutoReboot.Enabled ||
            !string.Equals(before.WindowsAutomation.AutoReboot.Mode, after.WindowsAutomation.AutoReboot.Mode, StringComparison.OrdinalIgnoreCase));
        Add("Driver automation changes.", "Driverautomatisering endres.", before.AutomaticDrivers != after.AutomaticDrivers);
        Add("Application automation changes.", "Programautomatisering endres.", before.AutomaticApplications != after.AutomaticApplications);
        if (lines.Count == 0)
            lines.Add(norwegian ? "Ingen innstillinger endres." : "No settings change.");
        lines.Add(norwegian
            ? "Utkastet lagres ikke før du trykker Lagre endringer."
            : "The draft is not saved until you press Save changes.");
        return lines;
    }

    private static UpdatePolicy Clone(UpdatePolicy current)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(current);
        var copy = System.Text.Json.JsonSerializer.Deserialize<UpdatePolicy>(json) ?? new UpdatePolicy();
        copy.Normalize();
        return copy;
    }
}
