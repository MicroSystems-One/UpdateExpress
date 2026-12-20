using System;
using System.Collections.Generic;

namespace UpdateExpress.Services;

/// <summary>
/// App UI language helpers. English keys map through <see cref="UiStrings"/>.
/// A future language adds a table in UiStrings; call sites keep the English key.
/// </summary>
internal static class AppLanguage
{
    public static bool IsNorwegian =>
        string.Equals(ReminderSchedule.Load().Language, "no", StringComparison.OrdinalIgnoreCase);

    /// <summary>Resolve an English UI key for the saved app language.</summary>
    public static string T(string englishKey) =>
        ForLanguage(englishKey, ReminderSchedule.Load().Language);

    /// <summary>Resolve an English UI key for a specific language code.</summary>
    public static string ForLanguage(string englishKey, string? language)
    {
        if (string.IsNullOrEmpty(englishKey)) return englishKey;
        if (string.Equals(language, "no", StringComparison.OrdinalIgnoreCase)
            && UiStrings.Norwegian.TryGetValue(englishKey, out var norwegian))
            return norwegian;
        return englishKey;
    }

    /// <summary>Resolve and format an English UI key for the active app language.</summary>
    public static string Tf(string englishKey, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, T(englishKey), args);

    /// <summary>Resolve and format an English UI key for a specific language code.</summary>
    public static string FormatLanguage(string englishKey, string? language, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, ForLanguage(englishKey, language), args);

    public static string Yes => T("Yes");
    public static string No => T("No");
    public static string Cancel => T("Cancel");
    public static string Ok => T("OK");

    /// <summary>Legend line using the same button caption as the dialog chrome.</summary>
    public static string ButtonLegend(string buttonKey, string actionEnglishKey) =>
        T(buttonKey) + " = " + T(actionEnglishKey);
}
