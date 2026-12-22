using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using UpdateExpress.Models;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class ErrorCodeFixDialog : Window
{
    private readonly UpdateEntry _entry;
    private readonly bool _includeOptional;
    private readonly bool _allDrivers;
    private readonly WindowsUpdateErrorInfo _info;
    private readonly WindowsUpdateFixLevel? _preferred;
    private readonly bool _stillOffered;
    public bool Hidden { get; private set; }
    public bool ReinstallRequested { get; private set; }

    public ErrorCodeFixDialog(UpdateEntry entry, bool includeOptional = false, bool allDrivers = false, bool stillOffered = false)
    {
        InitializeComponent();
        AppIcon.Apply(this);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        _entry = entry;
        _includeOptional = includeOptional;
        _allDrivers = allDrivers;
        _stillOffered = stillOffered;
        _info = WindowsUpdateErrorCatalog.Lookup(entry.ErrorCode);
        _preferred = _info.RecommendedFix;
        bool norwegian = string.Equals(ReminderSchedule.Load().Language, "no", StringComparison.OrdinalIgnoreCase);
        string language = norwegian ? "no" : "en";

        CodeTitle.Text = string.IsNullOrWhiteSpace(_info.Code) ? AppLanguage.ForLanguage("Windows Update error", language) : _info.Code;
        NameText.Text = AppLanguage.ForLanguage(_info.Name, language);
        KnownBadge.Text = _info.IsKnown
            ? AppLanguage.ForLanguage("Known code in Update Express catalog", language)
            : AppLanguage.ForLanguage("Not in curated catalog — guidance is generic", language);
        SummaryText.Text = AppLanguage.ForLanguage(_info.Summary, language);
        GuidanceText.Text = AppLanguage.ForLanguage(_info.Guidance, language);
        FixLevelText.Text = _preferred is null
            ? AppLanguage.ForLanguage("Recommended automated fix: none (follow the guidance above first).", language)
            : AppLanguage.FormatLanguage("Recommended automated fix: {0} — {1}", language, _preferred, AppLanguage.ForLanguage(WindowsUpdateFixService.Describe(_preferred.Value), language));
        string offer = _stillOffered
            ? AppLanguage.ForLanguage("Windows still offers this update. Install again uses that offer.", language)
            : AppLanguage.ForLanguage("Windows is not offering this update now. It is already installed, or it is not available for this PC.", language);
        ContextText.Text =
            AppLanguage.ForLanguage("Update", language) + ": " + entry.Title + "\nKB: " + (string.IsNullOrWhiteSpace(entry.KB) ? "—" : entry.KB) + "\n" + AppLanguage.ForLanguage("Status", language) + ": " + HistoryStatusDisplay.Format(entry.Status, norwegian) + "\n\n" + offer;

        if (!string.IsNullOrWhiteSpace(_info.LearnMoreUrl) &&
            Uri.TryCreate(_info.LearnMoreUrl, UriKind.Absolute, out var uri))
            LearnMoreLink.NavigateUri = uri;
        else
            LearnMoreLink.NavigateUri = new Uri("https://learn.microsoft.com/en-us/windows/deployment/update/windows-update-error-reference");

        RunFixButton.IsEnabled = _preferred is not null;
        if (_preferred is null)
            RunFixButton.ToolTip = AppLanguage.ForLanguage("This code usually needs a manual step first (restart, sign-in, permissions).", language);
        ReinstallButton.Visibility = _stillOffered ? Visibility.Visible : Visibility.Collapsed;
        ReinstallButton.Content = AppLanguage.ForLanguage("Install again", language);
        HideButton.Content = AppLanguage.ForLanguage("Hide", language);
        RunFixButton.Content = AppLanguage.ForLanguage("Run recommended fix", language);
        ChooseFixButton.Content = AppLanguage.ForLanguage("Choose fix level…", language);
        CloseButton.Content = AppLanguage.ForLanguage("Close", language);
        UiLocalizer.Apply(this, language);
    }

    private void LearnMore_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            UiPrompt.Show(this, ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        e.Handled = true;
    }

    private void Hide_Click(object sender, RoutedEventArgs e)
    {
        HistoryArchive.HideFromDisplay(_entry);
        Hidden = true;
        Close();
    }

    private void Reinstall_Click(object sender, RoutedEventArgs e)
    {
        if (!_stillOffered) return;
        ReinstallRequested = true;
        Close();
    }

    private void RunFix_Click(object sender, RoutedEventArgs e)
    {
        if (_preferred is null) return;
        ShowFix(_preferred);
    }

    private void ChooseFix_Click(object sender, RoutedEventArgs e) => ShowFix(_preferred);

    private void ShowFix(WindowsUpdateFixLevel? preferred)
    {
        var owner = Owner;
        var dlg = new WindowsUpdateFixDialog(preferred, _entry, _includeOptional, _allDrivers) { Owner = owner ?? this };
        Close();
        dlg.ShowDialog();
        if (dlg.FixCompleted && owner is MainWindow main)
            _ = main.ReloadAfterWindowsUpdateFixAsync(dlg.ReplacedUpdateCache, dlg.ScanCompleted);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
