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
                return AppLanguage.ForLanguage(choice.English, norwegian ? "no" : "en");
        }
        return AppLanguage.FormatLanguage("{0} minutes", norwegian ? "no" : "en", minutes);
    }

    internal static string CountdownLabel(int seconds, bool norwegian)
    {
        int minutes = Math.Max(1, seconds / 60);
        return norwegian ? minutes + (minutes == 1 ? " minutt" : " minutter") : minutes + (minutes == 1 ? " minute" : " minutes");
    }

    /// <summary>True when the install clock falls inside the active working window. A window with equal start and end is not an active period.</summary>
    internal static bool InstallsDuringActiveHours(int installHour, int activeStart, int activeEnd) =>
        InstallsDuringActiveHours(installHour, 0, activeStart, activeEnd);

    /// <summary>Active start/end may be legacy hour (0–23) or minutes-from-midnight (≥ 24).</summary>
    internal static bool InstallsDuringActiveHours(int installHour, int installMinute, int activeStartStored, int activeEndStored)
    {
        int install = Math.Clamp(installHour, 0, 23) * 60 + SnapQuarterMinute(installMinute);
        int start = NormalizeActiveMinutes(activeStartStored);
        int end = NormalizeActiveMinutes(activeEndStored);
        if (start == end) return false;
        if (start < end)
            return install >= start && install < end;
        return install >= start || install < end;
    }

    internal static bool TryInstallHour(string? hhmm, out int hour) =>
        TryParseClock(hhmm, out hour, out _);

    /// <summary>Snaps minutes to 00 / 15 / 30 / 45 (nearest).</summary>
    internal static int SnapQuarterMinute(int minute)
    {
        minute = Math.Clamp(minute, 0, 59);
        int best = 0;
        int bestDist = int.MaxValue;
        foreach (int step in TimeClockCombos.QuarterMinutes)
        {
            int dist = Math.Abs(step - minute);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = step;
            }
        }
        return best;
    }

    /// <summary>
    /// Active-hours policy: 0–23 means hour:00 (legacy); ≥ 24 means minutes from midnight.
    /// 00:15 is stored as 39 so it is not read back as the legacy hour 15.
    /// </summary>
    internal static int NormalizeActiveMinutes(int stored)
    {
        if (stored <= 23)
            return Math.Clamp(stored, 0, 23) * 60;
        // 00:15 cannot use minutes-from-midnight 15, which collides with legacy hour 15.
        if (stored == 15 + 24)
            return 15;
        int clamped = Math.Clamp(stored, 0, 23 * 60 + 45);
        int hour = clamped / 60;
        int minute = SnapQuarterMinute(clamped % 60);
        return hour * 60 + minute;
    }

    internal static void SplitActiveStored(int stored, out int hour, out int minute)
    {
        int total = NormalizeActiveMinutes(stored);
        hour = total / 60;
        minute = total % 60;
    }

    /// <summary>
    /// Stores active hours. Exact hour:00 stays as legacy 0–23 so older files and tests keep working;
    /// non-zero quarter minutes use minutes-from-midnight. 00:15 packs as 39 because 15 is a legacy hour.
    /// </summary>
    internal static int PackActiveStored(int hour, int minute)
    {
        hour = Math.Clamp(hour, 0, 23);
        minute = SnapQuarterMinute(minute);
        if (minute == 0) return hour;
        int packed = hour * 60 + minute;
        // 00:15 → 15 would be decoded as 15:00. Offset that one colliding value by 24.
        return packed <= 23 ? packed + 24 : packed;
    }

    /// <summary>Displays a clock as TT:MM.</summary>
    internal static string FormatClock(int hour, int minute = 0) =>
        $"{Math.Clamp(hour, 0, 23):00}:{SnapQuarterMinute(minute):00}";

    /// <summary>Formats an active-hours stored value (legacy hour or minutes-from-midnight).</summary>
    internal static string FormatActiveStored(int stored)
    {
        SplitActiveStored(stored, out int hour, out int minute);
        return FormatClock(hour, minute);
    }

    /// <summary>
    /// Accepts TT:MM, T:MM, bare hour, or digit runs such as 1730 → 17:30.
    /// </summary>
    internal static bool TryParseClock(string? text, out int hour, out int minute)
    {
        hour = 0;
        minute = 0;
        string raw = (text ?? "").Trim();
        if (raw.Length == 0) return false;

        if (TimeSpan.TryParseExact(raw, @"hh\:mm", System.Globalization.CultureInfo.InvariantCulture, out var at) ||
            TimeSpan.TryParseExact(raw, @"h\:mm", System.Globalization.CultureInfo.InvariantCulture, out at))
        {
            if (at < TimeSpan.Zero || at >= TimeSpan.FromDays(1)) return false;
            hour = at.Hours;
            minute = at.Minutes;
            return true;
        }

        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.Length is 1 or 2)
        {
            if (!int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out hour) ||
                hour is < 0 or > 23)
                return false;
            minute = 0;
            return true;
        }

        if (digits.Length == 3)
        {
            hour = digits[0] - '0';
            if (!int.TryParse(digits.AsSpan(1, 2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out minute))
                return false;
            return hour is >= 0 and <= 23 && minute is >= 0 and <= 59;
        }

        if (digits.Length >= 4)
        {
            if (!int.TryParse(digits.AsSpan(0, 2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out hour) ||
                !int.TryParse(digits.AsSpan(2, 2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out minute))
                return false;
            return hour is >= 0 and <= 23 && minute is >= 0 and <= 59;
        }

        return false;
    }

    /// <summary>Keeps only digits while typing and inserts the colon after the hour.</summary>
    internal static string FormatClockTyping(string? text)
    {
        var digits = new string((text ?? "").Where(char.IsDigit).Take(4).ToArray());
        return digits.Length switch
        {
            0 => "",
            1 or 2 => digits,
            3 => digits[..2] + ":" + digits[2],
            _ => digits[..2] + ":" + digits[2..]
        };
    }

    internal static int CountDigitsBefore(string text, int index)
    {
        int count = 0;
        int limit = Math.Clamp(index, 0, text?.Length ?? 0);
        for (int i = 0; i < limit; i++)
        {
            if (char.IsDigit(text![i])) count++;
        }
        return count;
    }

    internal static int CaretAfterDigitCount(string formatted, int digitCount)
    {
        if (digitCount <= 0) return 0;
        int seen = 0;
        for (int i = 0; i < formatted.Length; i++)
        {
            if (!char.IsDigit(formatted[i])) continue;
            seen++;
            if (seen >= digitCount) return i + 1;
        }
        return formatted.Length;
    }

    /// <summary>Rewrites a live TextBox to TT:MM while preserving the caret among the digits.</summary>
    internal static void ApplyClockTyping(System.Windows.Controls.TextBox box)
    {
        if (box is null) return;
        string formatted = FormatClockTyping(box.Text);
        if (string.Equals(formatted, box.Text, StringComparison.Ordinal)) return;
        int digitsBefore = CountDigitsBefore(box.Text ?? "", box.SelectionStart);
        box.Text = formatted;
        box.CaretIndex = CaretAfterDigitCount(formatted, digitsBefore);
    }

    /// <summary>Normalizes a completed clock field to TT:MM with quarter-hour minutes.</summary>
    internal static bool TryNormalizeClockField(System.Windows.Controls.TextBox box, bool hourOnly)
    {
        if (box is null) return false;
        if (!TryParseClock(box.Text, out int hour, out int minute)) return false;
        box.Text = FormatClock(hour, hourOnly ? 0 : SnapQuarterMinute(minute));
        return true;
    }

    /// <summary>Snaps a HH:mm string to quarter-hour minutes when parseable.</summary>
    internal static string NormalizeQuarterClock(string? hhmm, string fallback = "00:00")
    {
        if (!TryParseClock(hhmm, out int hour, out int minute))
            return fallback;
        return FormatClock(hour, SnapQuarterMinute(minute));
    }

    internal static string RestartWindow(bool rebootEnabled, string? mode, int startStored, int endStored, bool norwegian)
    {
        string startLabel = FormatActiveStored(startStored);
        string endLabel = FormatActiveStored(endStored);
        if (!rebootEnabled)
            return norwegian
                ? "Omstart skjer bare når noen velger den."
                : "Restart happens only when someone chooses it.";
        if (string.Equals(mode, "outsideActiveHours", StringComparison.OrdinalIgnoreCase))
            return norwegian
                ? $"Automatisk omstart er tillatt utenom {startLabel}–{endLabel}."
                : $"Automatic restart is allowed outside {startLabel}–{endLabel}.";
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
