using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using UpdateExpress.Services;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using ComboBoxItem = System.Windows.Controls.ComboBoxItem;
using RadioButton = System.Windows.Controls.RadioButton;
using StackPanel = System.Windows.Controls.StackPanel;
using TextBlock = System.Windows.Controls.TextBlock;

namespace UpdateExpress;

/// <summary>Display preferences opened from the tray or the main-window left nav. Reminder schedule and automation stay in the main window.</summary>
public sealed class SettingsWindow : Window
{
    private readonly ReminderSchedule _schedule = ReminderSchedule.Load();
    private readonly RadioButton _english = new() { Content = "English", Margin = new Thickness(0, 0, 16, 0) };
    private readonly RadioButton _norwegian = new() { Content = "Norsk", Margin = new Thickness(0, 0, 16, 0) };
    private readonly RadioButton _clock12 = new() { Content = "12h", Margin = new Thickness(0, 0, 16, 0) };
    private readonly RadioButton _clock24 = new() { Content = "24h", Margin = new Thickness(0, 0, 16, 0) };
    private string Lang => _norwegian.IsChecked == true ? "no" : "en";
    private readonly RadioButton _appearanceLight = new() { Content = "Light", Margin = new Thickness(0, 0, 16, 0) };
    private readonly RadioButton _appearanceDark = new() { Content = "Dark", Margin = new Thickness(0, 0, 16, 0) };
    private readonly RadioButton _appearanceSystem = new() { Content = "System", Margin = new Thickness(0, 0, 16, 0) };
    private readonly ComboBox _dateFormat = new() { Width = 280, Height = 32, VerticalContentAlignment = System.Windows.VerticalAlignment.Center, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
    private readonly TextBlock _preview = new() { Margin = new Thickness(0, 14, 0, 0), Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x52, 0x61, 0x7A)), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _languageCaption = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock _appearanceCaption = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 6) };
    private readonly TextBlock _clockCaption = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 6) };
    private readonly TextBlock _dateCaption = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 6) };
    private readonly TextBlock _diagCaption = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 6) };
    private readonly CheckBox _verboseInstall = new() { Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock _diagPath = new()
    {
        Margin = new Thickness(0, 0, 0, 8),
        FontSize = 14,
        Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x52, 0x61, 0x7A)),
        TextWrapping = TextWrapping.Wrap
    };
    private readonly Button _openLogs = CreateDiagButton(marginRight: 8);
    private readonly Button _openLastLog = CreateDiagButton(marginRight: 8);
    private readonly Button _exportLog = CreateDiagButton(marginRight: 0);
    private readonly TextBlock _note = new() { Margin = new Thickness(0, 16, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x52, 0x61, 0x7A)) };
    private readonly Button _close = new() { HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
    private bool _applying;

    public SettingsWindow()
    {
        Width = 680;
        MinWidth = 640;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShellChrome.FitToWorkArea(this);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShellChrome.ApplyWindow(this);
        _english.GroupName = "SettingsLanguage";
        _norwegian.GroupName = "SettingsLanguage";
        _clock12.GroupName = "SettingsClock";
        _clock24.GroupName = "SettingsClock";
        _english.IsChecked = _schedule.Language != "no";
        _norwegian.IsChecked = _schedule.Language == "no";
        _clock24.IsChecked = _schedule.Use24HourClock;
        _clock12.IsChecked = !_schedule.Use24HourClock;
        _appearanceLight.GroupName = "SettingsAppearance";
        _appearanceDark.GroupName = "SettingsAppearance";
        _appearanceSystem.GroupName = "SettingsAppearance";
        string appearance = string.IsNullOrWhiteSpace(_schedule.Appearance) ? "light" : _schedule.Appearance.Trim().ToLowerInvariant();
        _appearanceDark.IsChecked = appearance == "dark";
        _appearanceSystem.IsChecked = appearance == "system";
        _appearanceLight.IsChecked = appearance is not ("dark" or "system");
        _verboseInstall.IsChecked = _schedule.VerboseInstallLogging;
        _dateFormat.Items.Add(new ComboBoxItem { Content = "", Tag = "text" });
        _dateFormat.Items.Add(new ComboBoxItem { Content = "", Tag = "dmy" });
        _dateFormat.Items.Add(new ComboBoxItem { Content = "", Tag = "iso" });
        _dateFormat.Items.Add(new ComboBoxItem { Content = "", Tag = "mdy" });
        string current = string.IsNullOrWhiteSpace(_schedule.DateFormat) ? "text" : _schedule.DateFormat;
        foreach (ComboBoxItem item in _dateFormat.Items)
            if (string.Equals(item.Tag as string, current, StringComparison.OrdinalIgnoreCase))
                _dateFormat.SelectedItem = item;
        if (_dateFormat.SelectedIndex < 0) _dateFormat.SelectedIndex = 0;
        _english.Checked += (_, _) => Apply(save: true);
        _norwegian.Checked += (_, _) => Apply(save: true);
        _clock12.Checked += (_, _) => Apply(save: true);
        _clock24.Checked += (_, _) => Apply(save: true);
        _appearanceLight.Checked += (_, _) => Apply(save: true);
        _appearanceDark.Checked += (_, _) => Apply(save: true);
        _appearanceSystem.Checked += (_, _) => Apply(save: true);
        _dateFormat.SelectionChanged += (_, _) => Apply(save: true);
        _verboseInstall.Checked += (_, _) => Apply(save: true);
        _verboseInstall.Unchecked += (_, _) => Apply(save: true);
        _openLogs.Click += (_, _) =>
        {
            try { AgentLog.OpenLogsFolder(); }
            catch (Exception ex) { UiPrompt.Show(this, ex.Message, "Update Express", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        _openLastLog.Click += (_, _) =>
        {
            try { AgentLog.OpenLastInstallLog(); }
            catch (Exception ex) { UiPrompt.Show(this, ex.Message, "Update Express", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        _exportLog.Click += (_, _) => ExportLastLog();
        _close.Click += (_, _) => Close();
        Content = new Border
        {
            Margin = new Thickness(16),
            Background = System.Windows.Media.Brushes.White,
            BorderBrush = ShellChrome.CardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(22),
            Child = new StackPanel
            {
                Children =
                {
                    _languageCaption,
                    new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { _english, _norwegian } },
                    _appearanceCaption,
                    new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { _appearanceLight, _appearanceDark, _appearanceSystem } },
                    _clockCaption,
                    new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { _clock12, _clock24 } },
                    _dateCaption,
                    _dateFormat,
                    _preview,
                    _diagCaption,
                    _verboseInstall,
                    _diagPath,
                    new StackPanel
                    {
                        Orientation = System.Windows.Controls.Orientation.Horizontal,
                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                        Children = { _openLogs, _openLastLog, _exportLog }
                    },
                    _note,
                    _close
                }
            }
        };
        Apply(save: false);
        AppTheme.EnsureStarted();
        AppTheme.Apply(this);
        MaxHeight = Math.Max(MinHeight, SystemParameters.WorkArea.Height - 24);
    }

    private static Button CreateDiagButton(double marginRight) =>
        new()
        {
            Height = 27,
            MinHeight = 27,
            MaxHeight = 27,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 0, marginRight, 0),
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            VerticalContentAlignment = System.Windows.VerticalAlignment.Center,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center,
            FontSize = 14
        };

    private void ExportLastLog()
    {
        try
        {
            var dlg = new SaveFileDialog
            {
                Title = AppLanguage.ForLanguage("Export install log", Lang),
                Filter = AppLanguage.ForLanguage("Log files (*.log)|*.log|Text files (*.txt)|*.txt|All files (*.*)|*.*", Lang),
                FileName = "UpdateExpress-last-install.log",
                OverwritePrompt = true
            };
            if (dlg.ShowDialog(this) != true) return;
            string? path = AgentLog.ExportLastInstallLog(dlg.FileName);
            if (path is null)
            {
                UiPrompt.Show(this,
                    AppLanguage.ForLanguage("No install log yet. Run Install / Update once first.", Lang),
                    "Update Express", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            UiPrompt.Show(this,
                AppLanguage.ForLanguage("Log exported to:\n", Lang) + path,
                "Update Express", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            UiPrompt.Show(this, ex.Message, "Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Apply(bool save)
    {
        if (_applying) return;
        _applying = true;
        try
        {
        bool norwegian = _norwegian.IsChecked == true;
        _schedule.Language = norwegian ? "no" : "en";
        _schedule.Appearance = _appearanceDark.IsChecked == true ? "dark" : _appearanceSystem.IsChecked == true ? "system" : "light";
        _schedule.Use24HourClock = _clock24.IsChecked == true;
        _schedule.DateFormat = (_dateFormat.SelectedItem as ComboBoxItem)?.Tag as string ?? "text";
        _schedule.VerboseInstallLogging = _verboseInstall.IsChecked == true;
        Title = AppLanguage.ForLanguage("Update Express – Settings", norwegian ? "no" : "en");
        AppIcon.Apply(this);
        _english.Content = AppLanguage.ForLanguage("English", norwegian ? "no" : "en");
        _norwegian.Content = AppLanguage.ForLanguage("Norsk", norwegian ? "no" : "en");
        _clock12.Content = AppLanguage.ForLanguage("12h", norwegian ? "no" : "en");
        _clock24.Content = AppLanguage.ForLanguage("24h", norwegian ? "no" : "en");
        _languageCaption.Text = AppLanguage.ForLanguage("Language", norwegian ? "no" : "en");
        _appearanceCaption.Text = AppLanguage.ForLanguage("Appearance", norwegian ? "no" : "en");
        _appearanceLight.Content = AppLanguage.ForLanguage("Light", norwegian ? "no" : "en");
        _appearanceDark.Content = AppLanguage.ForLanguage("Dark", norwegian ? "no" : "en");
        _appearanceSystem.Content = AppLanguage.ForLanguage("System", norwegian ? "no" : "en");
        _clockCaption.Text = AppLanguage.ForLanguage("Clock", norwegian ? "no" : "en");
        _dateCaption.Text = AppLanguage.ForLanguage("Date format", norwegian ? "no" : "en");
        _diagCaption.Text = AppLanguage.ForLanguage("Install / update diagnostics", norwegian ? "no" : "en");
        _verboseInstall.Content = AppLanguage.ForLanguage("Verbose logging (also verbose.log)", norwegian ? "no" : "en");
        _diagPath.Text = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            AppLanguage.ForLanguage("Install logs always go to:\n{0}\n(install-update.log / last-install.log). Upload last-install.log if icons/EXE disappear after update.", norwegian ? "no" : "en"),
            AgentLog.LogsDir);
        _openLogs.Content = AppLanguage.ForLanguage("Open log folder", norwegian ? "no" : "en");
        _openLastLog.Content = AppLanguage.ForLanguage("Open last log", norwegian ? "no" : "en");
        _exportLog.Content = AppLanguage.ForLanguage("Export log…", norwegian ? "no" : "en");
        _close.Content = AppLanguage.ForLanguage("Close", norwegian ? "no" : "en");
        _note.Text = AppLanguage.ForLanguage("Reminders, Windows automation, and proxy stay elsewhere. Proxy is in the left menu and the tray menu. Reminders and automation are in the main window.", norwegian ? "no" : "en");
        var sample = DateTime.Now;
        var savedLanguage = _schedule.Language;
        var savedClock = _schedule.Use24HourClock;
        foreach (ComboBoxItem item in _dateFormat.Items)
        {
            _schedule.DateFormat = item.Tag as string ?? "text";
            item.Content = _schedule.Format(sample);
        }
        _schedule.Language = savedLanguage;
        _schedule.Use24HourClock = savedClock;
        _schedule.DateFormat = (_dateFormat.SelectedItem as ComboBoxItem)?.Tag as string ?? "text";
        _preview.Text = (AppLanguage.ForLanguage("Example: ", norwegian ? "no" : "en")) + _schedule.Format(sample);
        if (save)
        {
            _schedule.Save();
            AppTheme.ApplyAll();
        }
        }
        finally { _applying = false; }
    }
}

