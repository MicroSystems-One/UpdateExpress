using System.Windows;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class FixItWindow : Window
{
    private readonly MainWindow _owner;
    private bool _detachOnClose = true;

    public FixItWindow(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        AppIcon.Apply(this);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        Owner = owner;
        ApplyLanguage(owner.ScheduleLanguageIsNorwegian());
    }

    private void ProblemPc_Click(object sender, RoutedEventArgs e) => _owner.FixItProblemPcPipeline();
    private void WindowsUpdateFix_Click(object sender, RoutedEventArgs e) => _owner.FixItWindowsUpdateFix();
    private void WuaDeepCheck_Click(object sender, RoutedEventArgs e) => _owner.FixItWuaDeepCheck();
    private void History_Click(object sender, RoutedEventArgs e) => _owner.FixItHistory();
    private void Export_Click(object sender, RoutedEventArgs e) => _owner.FixItExportCsv();
    private void ErrorReport_Click(object sender, RoutedEventArgs e) => _owner.FixItErrorReport();
    private void WuaStatusReport_Click(object sender, RoutedEventArgs e) => _owner.FixItWuaStatusReport();
    private void Diagnostics_Click(object sender, RoutedEventArgs e) => _owner.FixItDiagnostics();
    private void Health_Click(object sender, RoutedEventArgs e) => _owner.FixItHealth();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closed(object sender, EventArgs e)
    {
        if (_detachOnClose)
            _owner.DetachFixItWindow(this);
    }

    internal void SuppressDetach() => _detachOnClose = false;

    internal void ApplyLanguage(bool norwegian)
    {
        Title = AppLanguage.ForLanguage("Fix update issues – Windows Update repair", norwegian ? "no" : "en");
        TitleText.Text = Title;
        SubtitleText.Text = AppLanguage.ForLanguage("Repair and diagnose stuck Windows Update problems. History and status updates appear in the main window.", norwegian ? "no" : "en");

        string lang = norwegian ? "no" : "en";
        void SetButton(System.Windows.Controls.Button button, string english)
        {
            if (button.Tag is not string)
                button.Tag = english;
            string original = button.Tag as string ?? english;
            int split = original.LastIndexOf("  ", StringComparison.Ordinal);
            if (split >= 0)
            {
                string prefix = original[..(split + 2)];
                string label = original[(split + 2)..];
                button.Content = prefix + AppLanguage.ForLanguage(label, lang);
            }
            else
                button.Content = AppLanguage.ForLanguage(english, lang);
        }

        SetButton(ProblemPcButton, "🛠  Problem PC pipeline (diagnose → fix → retry)");
        SetButton(WindowsUpdateFixButton, "⚒  Windows Update fix");
        SetButton(WuaDeepCheckButton, "🔍  WUA deep check");
        SetButton(HistoryButton, "☷  Installation History");
        SetButton(ExportCsvButton, "↓  Export CSV");
        SetButton(ErrorReportButton, "📋  Error report");
        SetButton(WuaStatusReportButton, "📄  WUA status report");
        if (DiagnosticsButton.IsEnabled)
            SetButton(DiagnosticsButton, "⚙  Diagnostics");
        SetButton(HealthButton, "✓  Check Status");
        CloseButton.Content = AppLanguage.ForLanguage("Close", lang);

        void SetTip(System.Windows.Controls.Button button, string english) =>
            button.ToolTip = AppLanguage.ForLanguage(english, lang);

        SetTip(ProblemPcButton,
            "Runs WUA deep check, Medium/Deep fix when needed, then retries the update search and writes a report for RMM.");
        SetTip(WindowsUpdateFixButton,
            "Quick / Medium / Deep repair for stuck or empty Windows Update");
        SetTip(WuaDeepCheckButton,
            "Read-only deep analysis when Windows Update fix did not help (network, services, WUA). ~2–4 min.");
        SetTip(HistoryButton,
            "Show Windows Update installation history in the main window");
        SetTip(ExportCsvButton,
            "Export the current history list as a CSV file");
        SetTip(ErrorReportButton,
            "AI troubleshooting prompt from the last Windows Update fix");
        SetTip(WuaStatusReportButton,
            "Open the latest or a previous WUA deep check report");
        SetTip(DiagnosticsButton,
            "Collect WUA diagnostics and open the report in Notepad");
        SetTip(HealthButton,
            "Refresh history and pending updates (health check)");
    }
}

