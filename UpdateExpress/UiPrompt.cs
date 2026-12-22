using System.Windows;

namespace UpdateExpress;

/// <summary>
/// PC Assist confirmation and notice dialogs. Call sites keep the MessageBox shape;
/// the window uses the shared shell, fonts, and appearance.
/// </summary>
internal static class UiPrompt
{
    public static MessageBoxResult Show(string message) =>
        AppDialog.Show(message, "Windows Update Express");

    public static MessageBoxResult Show(string message, string caption) =>
        AppDialog.Show(message, caption);

    public static MessageBoxResult Show(string message, string caption, MessageBoxButton button) =>
        AppDialog.Show(message, caption, button);

    public static MessageBoxResult Show(string message, string caption, MessageBoxButton button, MessageBoxImage icon) =>
        AppDialog.Show(message, caption, button, icon);

    public static MessageBoxResult Show(Window? owner, string message) =>
        AppDialog.Show(owner, message, string.IsNullOrWhiteSpace(owner?.Title) ? "Windows Update Express" : owner.Title);

    public static MessageBoxResult Show(Window? owner, string message, string caption) =>
        AppDialog.Show(owner, message, caption);

    public static MessageBoxResult Show(Window? owner, string message, string caption, MessageBoxButton button) =>
        AppDialog.Show(owner, message, caption, button);

    public static MessageBoxResult Show(Window? owner, string message, string caption, MessageBoxButton button, MessageBoxImage icon) =>
        AppDialog.Show(owner, message, caption, button, icon);

    public static MessageBoxResult Show(
        Window? owner,
        string message,
        string caption,
        MessageBoxButton button,
        MessageBoxImage icon,
        MessageBoxResult defaultResult) =>
        AppDialog.Show(owner, message, caption, button, icon);

    /// <summary>Retry keeps the upgrade waiting; Cancel stops it.</summary>
    public static bool Retry(string message, string caption)
    {
        var result = AppDialog.Show(
            null,
            message,
            caption,
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            primaryLabel: Services.AppLanguage.T("Retry"),
            secondaryLabel: Services.AppLanguage.Cancel);
        return result == MessageBoxResult.OK;
    }

    internal static string NoticeCaption(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return "Windows Update Express";
        if (title.Contains("Windows Update Express", StringComparison.Ordinal))
            return title;
        return title.Replace("Update Express", "Windows Update Express", StringComparison.Ordinal);
    }
}
