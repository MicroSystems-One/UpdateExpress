namespace UpdateExpress.Services;

/// <summary>
/// Optional local label for this machine: the person who uses it, or the place it stands.
/// Empty is allowed. Stored with the existing local schedule settings.
/// </summary>
internal static class MachineTag
{
    public const int MaxLength = 20;

    /// <summary>Trim, drop line breaks, and cap at <see cref="MaxLength"/>. Empty stays empty.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var chars = value.Trim().Where(c => c is not ('\r' or '\n')).ToArray();
        string trimmed = new string(chars).Trim();
        if (trimmed.Length == 0) return "";
        return trimmed.Length <= MaxLength ? trimmed : trimmed[..MaxLength];
    }

    public static string Load() => Normalize(ReminderSchedule.Load().MachineTag);

    public static void Save(string? value)
    {
        var schedule = ReminderSchedule.Load();
        schedule.MachineTag = Normalize(value);
        schedule.Save();
    }

    /// <summary>Same empty display as other identity fields on the health page and PDF.</summary>
    public static string Display(string? value)
    {
        string normalized = Normalize(value);
        return normalized.Length == 0 ? "—" : normalized;
    }
}
