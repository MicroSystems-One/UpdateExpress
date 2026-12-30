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
using TextBox = System.Windows.Controls.TextBox;

namespace UpdateExpress;

/// <summary>Display preferences opened from the tray or the main-window left nav. Proxy settings open from this page. Reminder schedule and automation stay in the main window.</summary>
public sealed class SettingsView : System.Windows.Controls.UserControl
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
    private readonly ComboBox _dateFormat = new() { Width = 280 };
    private readonly TextBlock _preview = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _languageCaption = new();
    private readonly TextBlock _tagsCaption = new();
    private readonly TextBlock _tagsHint = new();
    private readonly TextBox _machineTag = new()
    {
        Name = "SettingsMachineTag",
        MaxLength = MachineTag.MaxLength,
        Width = 280,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Left
    };
    private readonly Button _saveTag = new() { Name = "SettingsMachineTagSave" };
    private readonly TextBlock _appearanceCaption = new();
    private readonly TextBlock _clockCaption = new();
    private readonly TextBlock _dateCaption = new();
    private readonly TextBlock _diagCaption = new();
    private readonly CheckBox _verboseInstall = new();
    private readonly TextBlock _diagPath = new() { Margin = new Thickness(0, 8, 0, 10) };
    private readonly Button _openLogs = new();
    private readonly Button _openLastLog = new();
    private readonly Button _exportLog = new();
    private readonly TextBlock _proxyCaption = new();
    private readonly Button _proxySettings = new() { Name = "SettingsProxyButton" };
    private readonly TextBlock _note = new() { Margin = new Thickness(0, 16, 0, 0) };
    private readonly Button _close = new() { HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
    private readonly ConnectivityStatusPanel _connectivityStatus = new();
    private bool _applying;
    private readonly bool _hostedInShell;
    internal event Action? Saved;
    internal event Action? ProxySettingsRequested;

    public SettingsView(bool hostedInShell = false)
    {
        _hostedInShell = hostedInShell;
        SettingsFormChrome.ApplyPage(this);
        SettingsFormChrome.StyleChoice(_english, new Thickness(0, 0, 6, 0));
        SettingsFormChrome.StyleChoice(_norwegian, new Thickness(0, 0, 6, 0));
        SettingsFormChrome.StyleChoice(_appearanceLight, new Thickness(0, 0, 6, 0));
        SettingsFormChrome.StyleChoice(_appearanceDark, new Thickness(0, 0, 6, 0));
        SettingsFormChrome.StyleChoice(_appearanceSystem, new Thickness(0, 0, 6, 0));
        SettingsFormChrome.StyleChoice(_clock12, new Thickness(0, 0, 6, 0));
        SettingsFormChrome.StyleChoice(_clock24, new Thickness(0, 0, 6, 0));
        SettingsFormChrome.StyleCaption(_languageCaption, new Thickness(0, 0, 0, 8));
        SettingsFormChrome.StyleCaption(_tagsCaption, new Thickness(0, 16, 0, 8));
        SettingsFormChrome.StyleSecondary(_tagsHint);
        SettingsFormChrome.StyleInput(_machineTag);
        SettingsFormChrome.StyleCaption(_appearanceCaption, new Thickness(0, 0, 0, 8));
        SettingsFormChrome.StyleCaption(_clockCaption, new Thickness(0, 16, 0, 8));
        SettingsFormChrome.StyleCaption(_dateCaption, new Thickness(0, 16, 0, 8));
        SettingsFormChrome.StyleCaption(_diagCaption, new Thickness(0, 18, 0, 8));
        SettingsFormChrome.StyleCaption(_proxyCaption, new Thickness(0, 18, 0, 8));
        SettingsFormChrome.StyleCombo(_dateFormat);
        SettingsFormChrome.StyleSecondary(_preview);
        SettingsFormChrome.StyleSwitch(_verboseInstall, new Thickness(0, 0, 0, 8));
        SettingsFormChrome.StyleSecondary(_diagPath);
        SettingsFormChrome.StyleSecondary(_note);
        SettingsFormChrome.StyleSecondaryButton(_openLogs);
        SettingsFormChrome.StyleSecondaryButton(_openLastLog);
        SettingsFormChrome.StyleSecondaryButton(_exportLog, marginRight: 0);
        SettingsFormChrome.StyleSecondaryButton(_proxySettings, marginRight: 0);
        _proxySettings.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        _proxySettings.MinWidth = 180;
        SettingsFormChrome.StylePrimaryButton(_saveTag);
        _saveTag.Margin = new Thickness(8, 0, 0, 0);
        _saveTag.VerticalAlignment = System.Windows.VerticalAlignment.Center;
        SettingsFormChrome.StyleSecondaryButton(_close, marginRight: 0);
        _close.MinWidth = 88;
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
        _machineTag.Text = MachineTag.Normalize(_schedule.MachineTag);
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
        _machineTag.LostFocus += (_, _) => Apply(save: true);
        _saveTag.Click += (_, _) => Apply(save: true);
        _openLogs.Click += (_, _) =>
        {
            try { AgentLog.OpenLogsFolder(); }
            catch (Exception ex) { UiPrompt.Show(ShellHost.OwnerOf(this), ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        _openLastLog.Click += (_, _) =>
        {
            try { AgentLog.OpenLastInstallLog(); }
            catch (Exception ex) { UiPrompt.Show(ShellHost.OwnerOf(this), ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        _exportLog.Click += (_, _) => ExportLastLog();
        _proxySettings.Click += (_, _) => OpenProxySettings();
        _close.Click += (_, _) => Window.GetWindow(this)?.Close();
        _close.Visibility = hostedInShell ? Visibility.Collapsed : Visibility.Visible;
        var languageBlock = new StackPanel
        {
            Children =
            {
                _languageCaption,
                new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { _english, _norwegian } }
            }
        };
        var appearanceBlock = new StackPanel
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Children =
            {
                _appearanceCaption,
                new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { _appearanceLight, _appearanceDark, _appearanceSystem } }
            }
        };
        var languageAppearanceRow = new System.Windows.Controls.Grid
        {
            Name = "SettingsLanguageAppearanceRow"
        };
        languageAppearanceRow.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        languageAppearanceRow.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
        {
            Width = GridLength.Auto
        });
        System.Windows.Controls.Grid.SetColumn(languageBlock, 0);
        System.Windows.Controls.Grid.SetColumn(appearanceBlock, 1);
        appearanceBlock.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        languageAppearanceRow.Children.Add(languageBlock);
        languageAppearanceRow.Children.Add(appearanceBlock);

        var clockDateRow = new StackPanel
        {
            Name = "SettingsClockDateRow",
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Children =
            {
                new StackPanel
                {
                    Margin = new Thickness(0, 0, 32, 0),
                    VerticalAlignment = System.Windows.VerticalAlignment.Top,
                    Children =
                    {
                        _clockCaption,
                        new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { _clock12, _clock24 } }
                    }
                },
                new StackPanel
                {
                    VerticalAlignment = System.Windows.VerticalAlignment.Top,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Children = { _dateCaption, _dateFormat, _preview }
                }
            }
        };

        Content = SettingsFormChrome.PageCard(new StackPanel
        {
            Children =
            {
                _connectivityStatus,
                languageAppearanceRow,
                _tagsCaption,
                new StackPanel
                {
                    Name = "SettingsMachineTagRow",
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    Children = { _machineTag, _saveTag }
                },
                _tagsHint,
                clockDateRow,
                _diagCaption,
                _verboseInstall,
                _diagPath,
                new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    Children = { _openLogs, _openLastLog, _exportLog }
                },
                _proxyCaption,
                _proxySettings,
                _note,
                _close
            }
        });
        Apply(save: false);
        AppTheme.EnsureStarted();
    }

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
            if (dlg.ShowDialog(ShellHost.OwnerOf(this)) != true) return;
            string? path = AgentLog.ExportLastInstallLog(dlg.FileName);
            if (path is null)
            {
                UiPrompt.Show(ShellHost.OwnerOf(this),
                    AppLanguage.ForLanguage("No install log yet. Run Install / Update once first.", Lang),
                    "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            UiPrompt.Show(ShellHost.OwnerOf(this),
                AppLanguage.ForLanguage("Log exported to:\n", Lang) + path,
                "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            UiPrompt.Show(ShellHost.OwnerOf(this), ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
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
        _schedule.MachineTag = MachineTag.Normalize(_machineTag.Text);
        _english.Content = AppLanguage.ForLanguage("English", norwegian ? "no" : "en");
        _norwegian.Content = AppLanguage.ForLanguage("Norsk", norwegian ? "no" : "en");
        _clock12.Content = AppLanguage.ForLanguage("12h", norwegian ? "no" : "en");
        _clock24.Content = AppLanguage.ForLanguage("24h", norwegian ? "no" : "en");
        _languageCaption.Text = AppLanguage.ForLanguage("Language", norwegian ? "no" : "en");
        _tagsCaption.Text = AppLanguage.ForLanguage("Tags", norwegian ? "no" : "en");
        _saveTag.Content = AppLanguage.ForLanguage("Save", norwegian ? "no" : "en");
        _tagsHint.Text = AppLanguage.ForLanguage("Name of the person who uses the machine, or the place where the machine stands. Optional, max 20 characters.", norwegian ? "no" : "en");
        _tagsHint.Margin = new Thickness(0, 6, 0, 0);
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
        _proxyCaption.Text = AppLanguage.ForLanguage("Proxy settings", norwegian ? "no" : "en");
        _proxySettings.Content = AppLanguage.ForLanguage("Proxy settings", norwegian ? "no" : "en");
        _close.Content = AppLanguage.ForLanguage("Close", norwegian ? "no" : "en");
        _note.Text = AppLanguage.ForLanguage("Reminders and Windows automation stay elsewhere. Proxy settings are on this page. Reminders and automation are in the main window.", norwegian ? "no" : "en");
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
        _connectivityStatus.ApplyLanguage(norwegian ? "no" : "en");
        if (save)
        {
            _schedule.Save();
            AppTheme.ApplyAll();
            Saved?.Invoke();
        }
        }
        finally { _applying = false; }
    }

    /// <summary>Open the existing proxy page. This does not save language, appearance, or other Settings values.</summary>
    private void OpenProxySettings()
    {
        if (ProxySettingsRequested is not null)
        {
            ProxySettingsRequested.Invoke();
            return;
        }
        if (ShellHost.OwnerOf(this) is MainWindow main)
        {
            main.ShowProxySettings();
            return;
        }
        var window = new ProxySettingsWindow();
        Window? owner = ShellHost.OwnerOf(this);
        if (owner is not null)
            window.Owner = owner;
        window.Show();
    }
}

