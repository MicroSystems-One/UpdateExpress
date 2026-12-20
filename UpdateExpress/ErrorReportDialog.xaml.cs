using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class ErrorReportDialog : Window
{
    public ErrorReportDialog()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        UiLocalizer.Apply(this);
        Loaded += (_, _) => LoadReport();
    }

    private void LoadReport()
    {
        string? prompt = WindowsUpdateFixReport.LoadLatestPrompt();
        if (string.IsNullOrWhiteSpace(prompt))
        {
            ReportBox.Text =
                AppLanguage.T("No Windows Update fix report yet.") + "\n\n" +
                AppLanguage.T("Run Windows Update fix (Quick / Medium / Deep) first.") + "\n" +
                AppLanguage.T("If any step fails, this dialog will show a copyable AI troubleshooting prompt.");
            return;
        }
        ReportBox.Text = prompt;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(ReportBox.Text ?? "");
            UiPrompt.Show(this, AppLanguage.T("Copied to clipboard."), AppLanguage.T("Error report"),
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            UiPrompt.Show(this, AppLanguage.T("Could not copy: ") + ex.Message, AppLanguage.T("Error report"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(WindowsUpdateFixReport.DirectoryPath);
            Process.Start(new ProcessStartInfo
            {
                FileName = WindowsUpdateFixReport.DirectoryPath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            UiPrompt.Show(this, ex.Message, AppLanguage.T("Error report"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
