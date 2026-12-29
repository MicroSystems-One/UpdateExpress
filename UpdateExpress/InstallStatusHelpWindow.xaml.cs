using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class InstallStatusHelpWindow : Window
{
    private static readonly Regex KbRegex = new(@"KB\d{5,8}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HResultRegex = new(@"0x[0-9A-Fa-f]{8}", RegexOptions.Compiled);

    private readonly string? _catalogQuery;
    private readonly string? _storeQuery;
    private readonly string? _learnMoreUrl;

    public InstallStatusHelpWindow(InstallationQueueItem item, bool norwegian)
    {
        InitializeComponent();
        AppIcon.Apply(this);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        string language = norwegian ? "no" : "en";
        Title = AppLanguage.ForLanguage("Installation help", language);
        HeadingText.Text = item.Name;
        StatusText.Text = AppLanguage.FormatLanguage("Status: {0}", language, item.State);
        SourceText.Text = AppLanguage.FormatLanguage("Source: {0}", language, item.Source);

        string detail = item.Tip?.Trim() ?? "";
        string? hresult = null;
        var hrMatch = HResultRegex.Match(item.State + " " + detail);
        if (hrMatch.Success)
        {
            hresult = hrMatch.Value;
            var info = WindowsUpdateErrorCatalog.Lookup(hresult);
            if (string.IsNullOrWhiteSpace(detail))
            {
                detail = string.IsNullOrWhiteSpace(info.Summary)
                    ? AppLanguage.FormatLanguage("Error code {0}.", language, hresult)
                    : $"{info.Code} — {info.Name}\n{info.Summary}";
                if (!string.IsNullOrWhiteSpace(info.Guidance))
                    detail += "\n\n" + info.Guidance;
            }
            _learnMoreUrl = info.LearnMoreUrl;
        }

        if (string.IsNullOrWhiteSpace(detail))
        {
            detail = AppLanguage.ForLanguage("No detailed error text was stored for this row. Check the Activity Log for technical output.", language);
        }

        DetailText.Text = detail;
        StepsText.Text = BuildSteps(item, language, hresult);
        WhatLabel.Text = AppLanguage.ForLanguage("What happened", language);
        TryLabel.Text = AppLanguage.ForLanguage("What you can try", language);
        CloseButton.Content = AppLanguage.ForLanguage("Close", language);
        CatalogButton.Content = AppLanguage.ForLanguage("Open Update Catalog", language);
        StoreButton.Content = AppLanguage.ForLanguage("Open Microsoft Store", language);
        LearnMoreButton.Content = AppLanguage.ForLanguage("Learn more", language);

        var kb = KbRegex.Match(item.Name);
        if (kb.Success)
        {
            _catalogQuery = kb.Value;
            CatalogButton.Visibility = Visibility.Visible;
        }
        else if (item.Source.Contains("Windows", StringComparison.OrdinalIgnoreCase))
        {
            _catalogQuery = item.Name.Length > 80 ? item.Name[..80] : item.Name;
            CatalogButton.Visibility = Visibility.Visible;
        }

        if (item.Source.Contains("WinGet", StringComparison.OrdinalIgnoreCase) ||
            item.State.Contains("tech mismatch", StringComparison.OrdinalIgnoreCase) ||
            item.State.Contains("teknologi-mismatch", StringComparison.OrdinalIgnoreCase))
        {
            _storeQuery = item.Name;
            StoreButton.Visibility = Visibility.Visible;
        }

        if (!string.IsNullOrWhiteSpace(_learnMoreUrl))
            LearnMoreButton.Visibility = Visibility.Visible;
    }

    private static string BuildSteps(InstallationQueueItem item, string language, string? hresult)
    {
        bool winget = item.Source.Contains("WinGet", StringComparison.OrdinalIgnoreCase);
        bool mismatch = item.State.Contains("tech mismatch", StringComparison.OrdinalIgnoreCase)
            || item.State.Contains("teknologi-mismatch", StringComparison.OrdinalIgnoreCase)
            || (item.Tip?.Contains("0x8A15008E", StringComparison.OrdinalIgnoreCase) ?? false)
            || (item.Tip?.Contains("-1978335090", StringComparison.OrdinalIgnoreCase) ?? false);
        bool userScope = item.State.Contains("user scope", StringComparison.OrdinalIgnoreCase)
            || item.State.Contains("brukeromfang", StringComparison.OrdinalIgnoreCase);

        if (winget && mismatch)
        {
            return AppLanguage.ForLanguage("1. Uninstall the existing install (Store app or MSI) if possible.\n2. Reinstall with winget, or upgrade in Microsoft Store if that was the original channel.\n3. Run Check for Updates / Check WinGet again afterwards.\n4. Update Express cannot switch install channels automatically for this error.", language);
        }

        if (winget && userScope)
        {
            return AppLanguage.ForLanguage("1. Open Microsoft Store and upgrade the app there (often the simplest for Store apps).\n2. Or retry in Update Express — it tries again for your user account, not the whole PC.\n3. Check the Activity Log if you need the technical WinGet output.", language);
        }

        if (winget && WingetReader.IsMsStoreSourceFailurePresentation(item.State, item.Tip))
        {
            return WingetReader.MsStoreSourceFailureSteps(norwegian: language == "no");
        }

        if (winget)
        {
            return AppLanguage.ForLanguage("1. Retry the upgrade as administrator.\n2. Uninstall/reinstall the package manually via winget or the vendor installer.\n3. Check the Activity Log for winget output.\n4. If the package is also in the Store, try upgrading there.", language);
        }

        if (!string.IsNullOrWhiteSpace(hresult))
        {
            return AppLanguage.ForLanguage("1. Use Fix update issues / the recommended Windows Update fix from the main window when the code is known.\n2. Download/install manually from the Microsoft Update Catalog (KB search).\n3. Run Check for Updates again after a fix or reboot.\n4. Restart is not automatic from Installation Manager.", language);
        }

        return AppLanguage.ForLanguage("1. Read the details above and the Activity Log.\n2. Retry installation as administrator.\n3. For Windows updates: search the KB in the Update Catalog.\n4. For applications: try manually via winget/Store/vendor.", language);
    }

    private void Catalog_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_catalogQuery)) return;
        OpenUrl("https://www.catalog.update.microsoft.com/Search.aspx?q=" + Uri.EscapeDataString(_catalogQuery));
    }

    private void Store_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_storeQuery)) return;
        OpenUrl("ms-windows-store://search/?query=" + Uri.EscapeDataString(_storeQuery));
    }

    private void LearnMore_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_learnMoreUrl))
            OpenUrl(_learnMoreUrl!);
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { UiPrompt.Show(ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
