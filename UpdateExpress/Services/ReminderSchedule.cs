using System.Globalization;
using System.IO;
using System.Text.Json;

namespace UpdateExpress.Services;

public sealed class ReminderSchedule
{
    public bool Use24HourClock { get; set; } = true;
    public string Language { get; set; } = "en";
    /// <summary>light, dark, or system. Missing values stay light.</summary>
    public string Appearance { get; set; } = "light";
    /// <summary>text (ddd dd MMM yyyy), dmy (dd.MM.yyyy), iso (yyyy-MM-dd), or mdy (MM/dd/yyyy).</summary>
    public string DateFormat { get; set; } = "text";
    /// <summary>
    /// When true, also mirror general agent activity into Logs\verbose.log.
    /// Install/upgrade/Defender steps always write to Logs\install-update.log regardless.
    /// </summary>
    public bool VerboseInstallLogging { get; set; }
    /// <summary>Optional local machine tag. Empty when the user left it blank. Max 20 characters.</summary>
    public string MachineTag { get; set; } = "";
    public bool Enabled { get; set; }
    /// <summary>Missing values stay on, so older schedule files keep every notice.</summary>
    public bool NotifyAvailableUpdates { get; set; } = true;
    public bool NotifyRestartRequired { get; set; } = true;
    public bool NotifyKnownIssues { get; set; } = true;
    public bool NotifyRemediation { get; set; } = true;
    public bool NotifyInstallFailures { get; set; } = true;
    public bool NotifyAgentFailures { get; set; } = true;
    // Monday = 0, Sunday = 6, Every day = 7
    public int Weekday { get; set; } = 2;
    public string Time { get; set; } = "20:00";
    public DateTime? LastPromptedOccurrence { get; set; }
    public DateTime? ConfirmedOccurrence { get; set; }
    public DateTime? SnoozedUntil { get; set; }
    /// <summary>
    /// Calendar date of a maintenance day that rolled past midnight without Confirm.
    /// Shown once on the next reminder, then cleared.
    /// </summary>
    public DateTime? MissedUnconfirmedDate { get; set; }

    private static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UpdateExpress");
    public static string SettingsPath => Path.Combine(DirectoryPath, "schedule.json");
    public static string EventsPath => Path.Combine(DirectoryPath, "reminder-events.jsonl");
    public static ReminderSchedule Load()
    {
        try { return File.Exists(SettingsPath) ? JsonSerializer.Deserialize<ReminderSchedule>(File.ReadAllText(SettingsPath)) ?? new() : new(); }
        catch (JsonException) { return new(); }
        catch (IOException) { return new(); }
    }
    public void Save()
    {
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
    public static void Log(string action, string description)
    {
        Directory.CreateDirectory(DirectoryPath);
        File.AppendAllText(EventsPath, JsonSerializer.Serialize(new { Timestamp = DateTimeOffset.Now, Action = action, Description = description }) + Environment.NewLine);
    }
    public string Format(DateTime time)
    {
        var culture = string.Equals(Language, "no", StringComparison.OrdinalIgnoreCase)
            ? CultureInfo.GetCultureInfo("nb-NO")
            : CultureInfo.GetCultureInfo("en-US");
        string date = (DateFormat ?? "text").Trim().ToLowerInvariant() switch
        {
            "dmy" => time.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
            "iso" => time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "mdy" => time.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture),
            _ => time.ToString("ddd dd MMM yyyy", culture)
        };
        string clock = Use24HourClock
            ? time.ToString("HH:mm", CultureInfo.InvariantCulture)
            : time.ToString("h:mm tt", CultureInfo.GetCultureInfo("en-US"));
        return date + " " + clock;
    }

    /// <summary>Date and clock without the leading weekday (for "Today …" / "I dag …" on the reminder line).</summary>
    public string FormatWithoutWeekday(DateTime time)
    {
        var culture = string.Equals(Language, "no", StringComparison.OrdinalIgnoreCase)
            ? CultureInfo.GetCultureInfo("nb-NO")
            : CultureInfo.GetCultureInfo("en-US");
        string date = (DateFormat ?? "text").Trim().ToLowerInvariant() switch
        {
            "dmy" => time.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
            "iso" => time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "mdy" => time.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture),
            _ => time.ToString("dd MMM yyyy", culture)
        };
        string clock = Use24HourClock
            ? time.ToString("HH:mm", CultureInfo.InvariantCulture)
            : time.ToString("h:mm tt", CultureInfo.GetCultureInfo("en-US"));
        return date + " " + clock;
    }

    /// <summary>
    /// Parse a stored or previously displayed Date/Time (ISO with optional seconds, or Settings formats).
    /// </summary>
    public static DateTime? TryParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string text = value.Trim();
        string[] exact =
        {
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd HH:mm",
            "dd.MM.yyyy HH:mm",
            "dd.MM.yyyy HH:mm:ss",
            "MM/dd/yyyy HH:mm",
            "MM/dd/yyyy h:mm tt",
            "MM/dd/yyyy HH:mm:ss",
            "ddd dd MMM yyyy HH:mm",
            "ddd dd MMM yyyy H:mm",
            "ddd dd MMM yyyy h:mm tt",
            "ddd dd MMM yyyy hh:mm tt"
        };
        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("nb-NO") })
        {
            foreach (var pattern in exact)
            {
                if (DateTime.TryParseExact(text, pattern, culture, DateTimeStyles.None, out var exactParsed))
                    return exactParsed;
            }
        }
        if (DateTime.TryParse(text, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out var en))
            return en;
        if (DateTime.TryParse(text, CultureInfo.GetCultureInfo("nb-NO"), DateTimeStyles.None, out var no))
            return no;
        return DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
    }

    /// <summary>Format a stored history/install timestamp using current Settings date + clock prefs.</summary>
    public string FormatDateValue(string? value) =>
        TryParseDate(value) is DateTime when ? Format(when) : (value ?? "");
    public DateTime NextOccurrence(DateTime now)
    {
        if (!TimeSpan.TryParseExact(Time, @"hh\:mm", System.Globalization.CultureInfo.InvariantCulture, out var at))
            throw new InvalidOperationException("Time must be HH:mm, for example 20:00.");
        int today = ((int)now.DayOfWeek + 6) % 7;
        int delta = Weekday == 7 ? 0 : (Weekday - today + 7) % 7;
        DateTime candidate = now.Date.AddDays(delta).Add(at);
        if (candidate < now) candidate = candidate.AddDays(Weekday == 7 ? 1 : 7);
        return candidate;
    }

    /// <summary>
    /// Next :00 or :30 strictly after <paramref name="now"/>.
    /// Returns null when that would cross midnight (caller should defer to next day).
    /// </summary>
    public static DateTime? NextHalfHourSlot(DateTime now)
    {
        DateTime candidate;
        if (now.Minute == 0 && now.Second == 0 && now.Millisecond == 0)
            candidate = now.AddMinutes(30);
        else if (now.Minute < 30)
            candidate = new DateTime(now.Year, now.Month, now.Day, now.Hour, 30, 0);
        else
            candidate = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddHours(1);

        return candidate.Date > now.Date ? null : candidate;
    }

    /// <summary>
    /// Slot to show for today's reminder: the scheduled time until it has passed,
    /// then the next half/full hour, or null when rolling would pass midnight.
    /// </summary>
    public static DateTime? EffectiveReminderSlot(DateTime now, TimeSpan scheduledTime)
    {
        var due = now.Date.Add(scheduledTime);
        if (now < due) return null; // not due yet
        if (now <= due.AddMinutes(1)) return due;
        return NextHalfHourSlot(now);
    }
}
