using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>First-run / Change setup wizard: profile → hours → install days → reboot → extras → summary.</summary>
public sealed class SetupWizardWindow : Window
{
    private bool _norwegian;
    private string W(string englishKey) => AppLanguage.ForLanguage(englishKey, _norwegian ? "no" : "en");
    private int _step;
    private string _profile = "private";
    private int _activeStart = 8;
    private int _activeEnd = 16;
    private int _daysMask = MaintenanceSetup.AllDaysMask;
    private string _installTime = "18:00";
    private string _rebootChoice = "confirm"; // off | confirm | outsideActiveHours
    private bool _drivers;
    private bool _apps;
    private string _machineTag = MachineTag.Load();
    private System.Windows.Controls.TextBox? _machineTagBox;

    private readonly TextBlock _brand;
    private readonly System.Windows.Controls.Image _brandIcon;
    private readonly Border _doneBadge;
    private readonly TextBlock _title;
    private readonly TextBlock _body;
    private readonly StackPanel _content;
    private readonly Button _back;
    private readonly Button _next;
    private readonly Button _skip;
    private readonly StackPanel _progress;
    private readonly System.Windows.Controls.CheckBox[] _dayBoxes = new System.Windows.Controls.CheckBox[7];
    private TimeClockCombos? _installTimeClock;
    private TimeClockCombos? _activeStartClock;
    private TimeClockCombos? _activeEndClock;
    private readonly Style _footerStyle;
    private readonly Style _primaryStyle;

    private readonly bool _server;
    private readonly bool _serverTestSwitch;

    public bool Completed { get; private set; }

    public SetupWizardWindow(Window? owner = null)
        : this(owner, UpdatePolicy.Load(), MaintenanceSetup.SetupTreatsThisMachineAsServer, MaintenanceSetup.ServerTestSwitchOn)
    {
    }

    /// <param name="saved">The policy the wizard starts from: what is saved on this machine.</param>
    internal SetupWizardWindow(Window? owner, UpdatePolicy saved, bool serverOs, bool serverTestSwitch, bool? norwegian = null)
    {
        _server = serverOs;
        _serverTestSwitch = serverTestSwitch;
        _norwegian = norwegian ?? MaintenanceSetup.IsNorwegian();
        Owner = owner;
        Title = W("Update Express – Setup");
        AppIcon.Apply(this);
        Width = 640;
        Height = 620;
        MinWidth = 560;
        MinHeight = 500;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ShellChrome.ApplyWindow(this);
        Background = Brushes.White;
        ShellChrome.FitToWorkArea(this);
        ResizeMode = ResizeMode.CanResizeWithGrip;

        var root = new DockPanel { Margin = new Thickness(28, 24, 28, 20) };
        Content = root;

        var bottom = new StackPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        _progress = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 12, 0, 12)
        };
        bottom.Children.Add(_progress);

        // Fixed 27px footer row: Skip left, Back+Next/Finish right — same line on every step.
        var footer = new Grid
        {
            Height = 27,
            MinHeight = 27,
            MaxHeight = 27,
            VerticalAlignment = System.Windows.VerticalAlignment.Bottom
        };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bottom.Children.Add(footer);

        _footerStyle = CreateFooterButtonStyle(primary: false);
        _primaryStyle = CreateFooterButtonStyle(primary: true);
        _skip = FooterButton(W("Skip"), _footerStyle);
        _skip.Click += (_, _) => Skip();
        Grid.SetColumn(_skip, 0);
        footer.Children.Add(_skip);

        _back = FooterButton(W("Back"), _footerStyle);
        _back.IsEnabled = false;
        _back.Click += (_, _) => { _step = Math.Max(0, _step - 1); Render(); };
        Grid.SetColumn(_back, 2);
        footer.Children.Add(_back);

        _next = FooterButton(W("Next"), _primaryStyle);
        _next.FontWeight = FontWeights.SemiBold;
        _next.Click += (_, _) => GoNext();
        Grid.SetColumn(_next, 4);
        footer.Children.Add(_next);

        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        _brandIcon = new System.Windows.Controls.Image
        {
            Source = AppIcon.Source,
            Width = 36,
            Height = 36,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 10)
        };
        header.Children.Add(_brandIcon);

        _doneBadge = new Border
        {
            Width = 56,
            Height = 56,
            CornerRadius = new CornerRadius(16),
            Background = new SolidColorBrush(Color.FromRgb(232, 245, 236)),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 12),
            Visibility = Visibility.Collapsed,
            Child = new TextBlock
            {
                Text = "✓",
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(16, 124, 65)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            }
        };
        header.Children.Add(_doneBadge);

        _brand = new TextBlock
        {
            Text = "Update Express",
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(97, 97, 97)),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 4)
        };
        header.Children.Add(_brand);
        _title = new TextBlock
        {
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(36, 36, 36)),
            TextWrapping = TextWrapping.Wrap
        };
        AppIcon.Apply(this);
        header.Children.Add(_title);
        _body = new TextBlock
        {
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(97, 97, 97)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        };
        header.Children.Add(_body);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(scroll);
        _content = new StackPanel();
        scroll.Content = _content;

        // Seed from existing policy if any.
        var policy = saved;
        policy.Normalize();
        _profile = MaintenanceSetup.InitialProfile(policy.SetupProfile, _server, "private");
        _activeStart = policy.WindowsAutomation.AutoReboot.ActiveHoursStart;
        _activeEnd = policy.WindowsAutomation.AutoReboot.ActiveHoursEnd;
        _daysMask = policy.InstallDaysMask == 0 ? MaintenanceSetup.AllDaysMask : policy.InstallDaysMask;
        _installTime = MaintenanceSetup.NormalizeTime(policy.InstallTime, "18:00");
        _drivers = policy.AutomaticDrivers;
        _apps = policy.AutomaticApplications;
        if (!policy.WindowsAutomation.AutoReboot.Enabled) _rebootChoice = "off";
        else if (string.Equals(policy.WindowsAutomation.AutoReboot.Mode, "outsideActiveHours", StringComparison.OrdinalIgnoreCase))
            _rebootChoice = "outsideActiveHours";
        else _rebootChoice = "confirm";

        Render();
        RoundedWindowChrome.Apply(this);
    }

    private void Skip()
    {
        var policy = UpdatePolicy.Load();
        policy.Normalize();
        MaintenanceSetup.ApplySkipChoice(policy, _server);
        policy.Save();
        MaintenanceSetup.SyncReminderFromPolicy(policy);
        Completed = true;
        DialogResult = true;
        Close();
    }

    private void GoNext()
    {
        if (!CommitStep()) return;
        if (_step >= 6)
        {
            Finish();
            return;
        }
        _step++;
        Render();
    }

    private void Finish()
    {
        var policy = UpdatePolicy.Load();
        policy.Normalize();
        MaintenanceSetup.ApplyProfileDefaults(policy, _profile);
        // Re-apply user overrides from later steps (profile defaults first, then edits).
        policy.WindowsAutomation.AutoReboot.ActiveHoursStart = _activeStart;
        policy.WindowsAutomation.AutoReboot.ActiveHoursEnd = _activeEnd;
        MaintenanceSetup.ApplyToPolicy(policy, _daysMask, _installTime);
        policy.WindowsAutomation.AutoReboot.Enabled = _rebootChoice != "off";
        policy.WindowsAutomation.AutoReboot.Mode = _rebootChoice == "outsideActiveHours" ? "outsideActiveHours" : "confirm";
        policy.WindowsAutomation.NeverAutoReboot = !policy.WindowsAutomation.AutoReboot.Enabled;
        policy.AutomaticDrivers = _drivers;
        policy.AutomaticApplications = _apps;
        policy.SetupCompleted = true;
        policy.SetupProfile = _profile;
        policy.Save();
        MaintenanceSetup.SyncReminderFromPolicy(policy);
        MachineTag.Save(_machineTag);
        Completed = true;
        DialogResult = true;
        Close();
    }

    private bool CommitStep()
    {
        switch (_step)
        {
            case 1:
                // profile radios already bound
                MaintenanceSetup.ApplyProfileDefaults(UpdatePolicy.Load(), _profile); // only to seed defaults into local fields
                var seeded = UpdatePolicy.Load();
                MaintenanceSetup.ApplyProfileDefaults(seeded, _profile);
                _activeStart = seeded.WindowsAutomation.AutoReboot.ActiveHoursStart;
                _activeEnd = seeded.WindowsAutomation.AutoReboot.ActiveHoursEnd;
                _daysMask = seeded.InstallDaysMask;
                _installTime = seeded.InstallTime;
                if (!seeded.WindowsAutomation.AutoReboot.Enabled) _rebootChoice = "off";
                else if (string.Equals(seeded.WindowsAutomation.AutoReboot.Mode, "outsideActiveHours", StringComparison.OrdinalIgnoreCase))
                    _rebootChoice = "outsideActiveHours";
                else _rebootChoice = "confirm";
                CaptureMachineTag();
                break;
            case 2:
                if (_activeStartClock is null || _activeEndClock is null)
                {
                    UiPrompt.Show(this,
                        W("Check the active hours."),
                        UiPrompt.NoticeCaption(Title), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
                _activeStart = _activeStartClock.GetActiveStored();
                _activeEnd = _activeEndClock.GetActiveStored();
                break;
            case 3:
                int mask = 0;
                for (int i = 0; i < 7; i++)
                    if (_dayBoxes[i]?.IsChecked == true) mask |= 1 << i;
                if (mask == 0)
                {
                    UiPrompt.Show(this,
                        W("Select at least one day."),
                        UiPrompt.NoticeCaption(Title), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
                _daysMask = mask;
                CaptureInstallTimeFromClock();
                break;
            case 4:
                // reboot radios
                break;
            case 5:
                break;
        }
        return true;
    }

    private void Render()
    {
        CaptureMachineTag();
        _installTimeClock = null;
        _activeStartClock = null;
        _activeEndClock = null;
        _machineTagBox = null;
        _content.Children.Clear();
        Title = W("Update Express – Setup");
        _skip.Content = W("Skip");
        _back.Content = W("Back");
        _back.IsEnabled = _step > 0;
        _back.Visibility = _step == 0 ? Visibility.Collapsed : Visibility.Visible;
        _next.Content = _step == 0
            ? W("Get started")
            : _step >= 6
                ? W("Finish")
                : W("Continue");
        _skip.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyHeaderAlignment();
        RefreshProgress();

        switch (_step)
        {
            case 0:
                _title.Text = W("Welcome to Update Express");
                _body.Text = W("Update Express helps keep this PC current. Defender signatures update continuously. Other updates download in the background and install only in the windows you choose.");
                _content.Children.Add(LanguagePicker());
                _content.Children.Add(FeatureRow());
                _content.Children.Add(InfoLine(W("This wizard takes about a minute. You can change choices later under Maintenance.")));
                break;

            case 1:
                _title.Text = W("How is this PC used?");
                _body.Text = W("We suggest active hours, install days, and restart rules based on use.");
                _content.Children.Add(ProfileRadio("private", W("Private"),
                    W("Home use — softer evening window, ask before restart.")));
                _content.Children.Add(ProfileRadio("business", W("Business"),
                    W("Work PC — weekday hours, restart outside active hours.")));
                _content.Children.Add(ProfileRadio("both", W("Both"),
                    W("Mixed — weekday hours, ask before restart (safer).")));
                _content.Children.Add(ProfileRadio(MaintenanceSetup.ServerProfile, "Server",
                    MaintenanceSetup.ServerProfileTip(_norwegian)));
                if (_serverTestSwitch)
                    _content.Children.Add(new TextBlock
                    {
                        Text = MaintenanceSetup.ServerTestSwitchNote(_norwegian),
                        FontSize = 14,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(196, 43, 28)),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 0)
                    });
                _content.Children.Add(new TextBlock
                {
                    Text = W("Tags"),
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 12, 0, 4)
                });
                _content.Children.Add(new TextBlock
                {
                    Text = W("Name of the person who uses the machine, or the place where the machine stands. Optional, max 20 characters."),
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.FromRgb(97, 97, 97)),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 6)
                });
                _machineTagBox = new System.Windows.Controls.TextBox
                {
                    Text = _machineTag,
                    MaxLength = MachineTag.MaxLength,
                    Width = 280,
                    Height = 28,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left
                };
                _machineTagBox.LostFocus += (_, _) => CaptureMachineTag();
                _content.Children.Add(_machineTagBox);
                break;

            case 2:
                _title.Text = W("Normal work / active hours");
                _body.Text = W("We avoid restarts in this period when possible. Updates may still download anytime. Choose hour and 15-minute steps.");
                var hoursCard = Card();
                var hours = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                hours.Children.Add(new TextBlock { Text = W("From"), VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                _activeStartClock = TimeClockCombos.Create(MaintenancePresentation.FormatActiveStored(_activeStart), new Thickness(0, 0, 12, 0));
                hours.Children.Add(_activeStartClock.Panel);
                hours.Children.Add(new TextBlock { Text = W("to"), VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                _activeEndClock = TimeClockCombos.Create(MaintenancePresentation.FormatActiveStored(_activeEnd));
                hours.Children.Add(_activeEndClock.Panel);
                hours.Children.Add(new TextBlock { Text = W(" (15 min)"), VerticalAlignment = System.Windows.VerticalAlignment.Center, Foreground = ShellChrome.TextSecondary, Margin = new Thickness(8, 0, 0, 0) });
                hoursCard.Child = hours;
                _content.Children.Add(hoursCard);
                break;

            case 3:
                _title.Text = W("When may updates be installed?");
                _body.Text = W("Pick one or more days and one clock time (hour + 15-minute steps). Same time for all selected days. Defender still runs continuously.");
                var days = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
                var labels = MaintenanceSetup.DayLabelsEn.Select(day => W(day)).ToArray();
                for (int i = 0; i < 7; i++)
                {
                    int idx = i;
                    var box = new System.Windows.Controls.CheckBox
                    {
                        Content = labels[i],
                        IsChecked = MaintenanceSetup.HasDay(_daysMask, i),
                        Margin = new Thickness(0, 0, 12, 8),
                        VerticalContentAlignment = System.Windows.VerticalAlignment.Center
                    };
                    box.Checked += (_, _) => SyncDaysMaskFromBoxes();
                    box.Unchecked += (_, _) => SyncDaysMaskFromBoxes();
                    _dayBoxes[i] = box;
                    days.Children.Add(box);
                }
                _content.Children.Add(days);
                var presets = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                presets.Children.Add(PresetButton(W("Weeknights 18:00"), () =>
                {
                    CaptureInstallTimeFromClock();
                    _daysMask = 0b0011111; // Mon-Fri
                    _installTime = "18:00";
                    Render();
                }));
                presets.Children.Add(PresetButton(W("Tue + Fri 18:00"), () =>
                {
                    CaptureInstallTimeFromClock();
                    _daysMask = (1 << 1) | (1 << 4);
                    _installTime = "18:00";
                    Render();
                }));
                presets.Children.Add(PresetButton(W("Weekend morning 10:00"), () =>
                {
                    CaptureInstallTimeFromClock();
                    _daysMask = (1 << 5) | (1 << 6);
                    _installTime = "10:00";
                    Render();
                }));
                _content.Children.Add(presets);
                var timeRow = new WrapPanel();
                timeRow.Children.Add(new TextBlock
                {
                    Text = W("Time"),
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0)
                });
                _installTimeClock = TimeClockCombos.Create(_installTime);
                _installTimeClock.Changed += CaptureInstallTimeFromClock;
                timeRow.Children.Add(_installTimeClock.Panel);
                _content.Children.Add(timeRow);
                break;

            case 4:
                _title.Text = W("If Windows requires a restart");
                _body.Text = W("Firmware always stays manual. You can change this later.");
                _content.Children.Add(RebootRadio("confirm", W("Ask me before restarting")));
                _content.Children.Add(RebootRadio("outsideActiveHours", W("Restart automatically outside active hours")));
                _content.Children.Add(RebootRadio("off", W("I'll restart myself")));
                break;

            case 5:
                _title.Text = W("Optional: drivers and apps");
                _body.Text = W("Windows updates follow the choices above. Drivers and WinGet apps can use the same ask-before-install path.");
                _content.Children.Add(ToggleRow(
                    W("Drivers automatic (ask before install; firmware manual)"),
                    W("Ask before installing driver updates. Firmware stays manual."),
                    _drivers,
                    value => _drivers = value));
                _content.Children.Add(ToggleRow(
                    W("Applications automatic (WinGet, ask before install)"),
                    W("Ask before installing WinGet application updates."),
                    _apps,
                    value => _apps = value));
                break;

            default:
                _title.Text = W("You're all set");
                _body.Text = W("This is your maintenance setup. Press Finish to save.");
                var draft = UpdatePolicy.Load();
                draft.Normalize();
                draft.SetupProfile = _profile;
                draft.WindowsAutomation.AutoReboot.ActiveHoursStart = _activeStart;
                draft.WindowsAutomation.AutoReboot.ActiveHoursEnd = _activeEnd;
                MaintenanceSetup.ApplyToPolicy(draft, _daysMask, _installTime);
                draft.WindowsAutomation.AutoReboot.Enabled = _rebootChoice != "off";
                draft.WindowsAutomation.AutoReboot.Mode = _rebootChoice == "outsideActiveHours" ? "outsideActiveHours" : "confirm";
                draft.AutomaticDrivers = _drivers;
                draft.AutomaticApplications = _apps;
                var summaryCard = Card();
                summaryCard.Child = new TextBlock
                {
                    Text = MaintenanceSetup.SummaryText(draft, _norwegian),
                    FontSize = 14,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22
                };
                _content.Children.Add(summaryCard);
                break;
        }
    }

    private void ApplyHeaderAlignment()
    {
        bool centered = _step is 0 or 6;
        var align = centered ? TextAlignment.Center : TextAlignment.Left;
        var horizontal = centered ? System.Windows.HorizontalAlignment.Center : System.Windows.HorizontalAlignment.Left;
        _title.TextAlignment = align;
        _body.TextAlignment = align;
        _title.HorizontalAlignment = horizontal;
        _body.HorizontalAlignment = horizontal;
        _brand.Visibility = _step == 6 ? Visibility.Collapsed : Visibility.Visible;
        _brandIcon.Visibility = _step == 6 ? Visibility.Collapsed : Visibility.Visible;
        _doneBadge.Visibility = _step == 6 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshProgress()
    {
        _progress.Children.Clear();
        for (int i = 0; i <= 6; i++)
        {
            bool current = i == _step;
            _progress.Children.Add(new Ellipse
            {
                Width = current ? 18 : 8,
                Height = 8,
                Margin = new Thickness(3, 0, 3, 0),
                Fill = current
                    ? new SolidColorBrush(Color.FromRgb(0, 95, 184))
                    : new SolidColorBrush(Color.FromRgb(208, 208, 208))
            });
        }
    }

    private UIElement LanguagePicker()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 16, 0, 8), HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        panel.Children.Add(new TextBlock
        {
            Text = W("Choose your language"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = ShellChrome.TextPrimary,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 4)
        });
        panel.Children.Add(new TextBlock
        {
            Text = W("You can change this later in Settings."),
            FontSize = 12,
            Foreground = ShellChrome.TextSecondary,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8)
        });
        var chips = new WrapPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        chips.Children.Add(LanguageChip("English", norwegian: false));
        chips.Children.Add(LanguageChip("Norsk", norwegian: true));
        panel.Children.Add(chips);
        return panel;
    }

    private Button LanguageChip(string label, bool norwegian)
    {
        bool selected = _norwegian == norwegian;
        var button = new Button
        {
            Content = label,
            Style = selected ? _primaryStyle : _footerStyle,
            Height = 27,
            MinHeight = 27,
            MaxHeight = 27,
            MinWidth = 96,
            Margin = new Thickness(4, 0, 4, 0),
            Padding = new Thickness(12, 0, 12, 0)
        };
        button.Click += (_, _) => ApplyWizardLanguage(norwegian);
        return button;
    }

    private void ApplyWizardLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        var schedule = ReminderSchedule.Load();
        schedule.Language = norwegian ? "no" : "en";
        schedule.Save();
        Render();
    }

    private UIElement FeatureRow()
    {
        var row = new WrapPanel
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 4)
        };
        row.Children.Add(FeatureChip(W("Updates")));
        row.Children.Add(FeatureChip(W("Health Check")));
        row.Children.Add(FeatureChip(W("Debloat")));
        return row;
    }

    private static Border FeatureChip(string label) => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(234, 243, 251)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(0, 95, 184)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(10, 4, 10, 4),
        Margin = new Thickness(4),
        Child = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0, 95, 184)),
            FontWeight = FontWeights.SemiBold
        }
    };

    private void SyncDaysMaskFromBoxes()
    {
        int mask = 0;
        for (int i = 0; i < 7; i++)
            if (_dayBoxes[i]?.IsChecked == true) mask |= 1 << i;
        if (mask != 0) _daysMask = mask;
    }

    /// <summary>
    /// Keep <see cref="_installTime"/> in sync when the dropdowns change so Next/Back/presets
    /// do not discard the selected clock.
    /// </summary>
    private void CaptureInstallTimeFromClock()
    {
        if (_installTimeClock is null) return;
        _installTime = _installTimeClock.GetClock();
    }

    private void CaptureMachineTag()
    {
        if (_machineTagBox is null) return;
        _machineTag = MachineTag.Normalize(_machineTagBox.Text);
    }

    private UIElement InfoLine(string text) => new TextBlock
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = TextAlignment.Center,
        Margin = new Thickness(0, 12, 0, 0),
        Foreground = new SolidColorBrush(Color.FromRgb(16, 124, 65))
    };

    private UIElement ProfileRadio(string value, string label, string tip)
    {
        var card = Card();
        card.Margin = new Thickness(0, 0, 0, 8);
        var panel = new StackPanel();
        var radio = new System.Windows.Controls.RadioButton
        {
            Content = label,
            GroupName = "Profile",
            IsChecked = string.Equals(_profile, value, StringComparison.OrdinalIgnoreCase),
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 2)
        };
        radio.Checked += (_, _) => _profile = value;
        panel.Children.Add(radio);
        panel.Children.Add(new TextBlock
        {
            Text = tip,
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(97, 97, 97)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(22, 0, 0, 0)
        });
        card.Child = panel;
        return card;
    }

    private UIElement RebootRadio(string value, string label)
    {
        var card = Card();
        card.Margin = new Thickness(0, 0, 0, 8);
        var radio = new System.Windows.Controls.RadioButton
        {
            Content = label,
            GroupName = "Reboot",
            IsChecked = _rebootChoice == value
        };
        radio.Checked += (_, _) => _rebootChoice = value;
        card.Child = radio;
        return card;
    }

    private UIElement ToggleRow(string title, string tip, bool isChecked, Action<bool> set)
    {
        var card = Card();
        card.Margin = new Thickness(0, 0, 0, 8);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        text.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = ShellChrome.TextPrimary,
            TextWrapping = TextWrapping.Wrap
        });
        text.Children.Add(new TextBlock
        {
            Text = tip,
            FontSize = 12,
            Foreground = ShellChrome.TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        });
        grid.Children.Add(text);
        var box = new System.Windows.Controls.CheckBox
        {
            IsChecked = isChecked,
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        };
        box.Checked += (_, _) => set(true);
        box.Unchecked += (_, _) => set(false);
        Grid.SetColumn(box, 1);
        grid.Children.Add(box);
        card.Child = grid;
        return card;
    }

    private static Border Card() => new()
    {
        Background = Brushes.White,
        BorderBrush = new SolidColorBrush(Color.FromRgb(240, 240, 240)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(12, 10, 12, 10)
    };

    private Button PresetButton(string label, Action apply)
    {
        var b = FooterButton(label, _footerStyle);
        b.Margin = new Thickness(0, 0, 8, 6);
        b.Click += (_, _) => apply();
        return b;
    }

    private static Button FooterButton(string content, Style style) => new()
    {
        Content = content,
        Style = style,
        Height = 27,
        MinHeight = 27,
        MaxHeight = 27,
        MinWidth = 88,
        Padding = new Thickness(10, 0, 10, 0),
        VerticalAlignment = System.Windows.VerticalAlignment.Stretch
    };

    private static Style CreateFooterButtonStyle(bool primary)
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty,
            primary ? new SolidColorBrush(Color.FromRgb(0, 95, 184)) : Brushes.White));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty,
            primary ? Brushes.White : new SolidColorBrush(Color.FromRgb(36, 36, 36))));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BorderBrushProperty,
            primary ? new SolidColorBrush(Color.FromRgb(0, 85, 168)) : new SolidColorBrush(Color.FromRgb(229, 229, 229))));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 27.0));
        style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 27.0));
        style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 27.0));
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.Name = "ButtonBorder";
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
        presenter.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(System.Windows.Controls.Control.PaddingProperty));
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty,
            primary ? new SolidColorBrush(Color.FromRgb(0, 74, 148)) : new SolidColorBrush(Color.FromRgb(243, 243, 243)),
            "ButtonBorder"));
        template.Triggers.Add(hover);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
        template.Triggers.Add(disabled);
        style.Setters.Add(new Setter(System.Windows.Controls.Control.TemplateProperty, template));
        return style;
    }
}
