using System.Windows;
using Microsoft.Win32;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class RepairImageSourceDialog : Window
{
    internal string? ImagePath { get; private set; }

    internal RepairImageSourceDialog(string recommendation)
    {
        InitializeComponent();
        AppIcon.Apply(this);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        RecommendationText.Text = recommendation;
        UiLocalizer.Apply(this);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = AppLanguage.T("Select sources\\install.esd"),
            Filter = AppLanguage.T("Windows image (install.esd, install.wim)") + "|*.esd;*.wim|" +
                     AppLanguage.T("ESD image") + "|*.esd|" +
                     AppLanguage.T("WIM image") + "|*.wim",
            FileName = "install.esd",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true)
            PathBox.Text = dialog.FileName;
    }

    private void Continue_Click(object sender, RoutedEventArgs e)
    {
        string? resolved = RepairImageAdvice.ResolveInstallImage(PathBox.Text);
        if (resolved == null)
        {
            UiPrompt.Show(this,
                AppLanguage.T("Choose the sources\\install.esd file from the Windows image recommended above, or the folder that contains it."),
                AppLanguage.T("Windows image for RestoreHealth"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }
        ImagePath = resolved;
        DialogResult = true;
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        ImagePath = null;
        DialogResult = false;
    }
}
