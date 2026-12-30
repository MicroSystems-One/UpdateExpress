using System.Windows;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>Window wrapper kept for any remaining callers. Proxy settings from the Settings page open in the main window.</summary>
public sealed class ProxySettingsWindow : Window
{
    public ProxySettingsWindow()
    {
        Title = AppLanguage.T("Update Express – Proxy Settings");
        AppIcon.Apply(this);
        MinWidth = 760;
        MinHeight = 620;
        Width = 900;
        Height = Math.Max(MinHeight, SystemParameters.WorkArea.Height - 24);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = new ProxySettingsView();
    }
}
