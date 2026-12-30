using System.Windows;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>Tray Settings window. The main-window left nav hosts <see cref="SettingsView"/> on the right.</summary>
public sealed class SettingsWindow : Window
{
    public SettingsWindow()
    {
        var view = new SettingsView(hostedInShell: false);
        Width = 680;
        MinWidth = 640;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShellChrome.FitToWorkArea(this);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShellChrome.ApplyWindow(this);
        Title = AppLanguage.ForLanguage("Update Express – Settings", ReminderSchedule.Load().Language == "no" ? "no" : "en");
        AppIcon.Apply(this);
        Content = view;
        view.Saved += () =>
        {
            Title = AppLanguage.ForLanguage("Update Express – Settings", ReminderSchedule.Load().Language == "no" ? "no" : "en");
            AppIcon.Apply(this);
        };
        view.ProxySettingsRequested += () =>
        {
            var proxy = new ProxySettingsWindow { Owner = this };
            proxy.Show();
        };
        AppTheme.EnsureStarted();
        AppTheme.Apply(this);
        MaxHeight = Math.Max(MinHeight, SystemParameters.WorkArea.Height - 24);
    }
}
