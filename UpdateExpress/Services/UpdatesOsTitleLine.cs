using System;

namespace UpdateExpress.Services;

/// <summary>
/// Updates page title-row OS caption. The OS name itself stays the live
/// <see cref="WindowsSupportReader"/> value already shown by the app.
/// </summary>
internal static class UpdatesOsTitleLine
{
    internal const string CaptionKey = "Your operating system: ";

    internal static string Caption(string? language) =>
        AppLanguage.ForLanguage(CaptionKey, language);

    /// <summary>
    /// Title-row text without the info icon: page title, caption, live OS name.
    /// </summary>
    internal static string Format(string pageTitle, string osName, string? language) =>
        pageTitle + " " + Caption(language) + (osName ?? "");
}
