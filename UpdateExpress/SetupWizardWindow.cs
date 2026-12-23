using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>First-run / Change setup wizard: profile → hours → install days → reboot → extras → summary.</summary>
public sealed class SetupWizardWindow : Window
{
    private readonly bool _norwegian;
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

    private readonly TextBlock _title;
    private readonly TextBlock _body;
    private readonly StackPanel _content;
    private readonly Button _back;
    private readonly Button _next;
    private readonly Button _skip;
    private readonly System.Windows.Controls.CheckBox[] _dayBoxes = new System.Windows.Controls.CheckBox[7];
    private TimeClockCombos? _installTimeClock;
    private TimeClockCombos? _activeStartClock;
    private TimeClockCombos? _activeEndClock;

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
        Height = 560;
        MinWidth = 560;
        MinHeight = 460;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        ResizeMode = ResizeMode.CanResizeWithGrip;

        var root = new DockPanel { Margin = new Thickness(22) };
        Content = root;

        // Fixed 27px footer row: Skip left, Back+Next/Finish right — same line on every step.
        var footer = new Grid
        {
            Height = 27,
            MinHeight = 27,
            MaxHeight = 27,
            Margin = new Thickness(0, 16, 0, 0),
            VerticalAlignment = System.Windows.VerticalAlignment.Bottom
        };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var footerStyle = CreateFooterButtonStyle();
        _skip = new Button
        {
            Content = W("Skip"),
            Style = footerStyle,
            Height = 27,
            MinHeight = 27,
            MaxHeight = 27,
            MinWidth = 88,
            Padding = new Thickness(10, 0, 10, 0),
            VerticalAlignment = System.Windows.VerticalAlignment.Stretch
        };
        _skip.Click += (_, _) => Skip();
        Grid.SetColumn(_skip, 0);
        footer.Children.Add(_skip);

        _back = new Button
        {
            Content = W("Back"),
            Style = footerStyle,
            Height = 27,
            MinHeight = 27,
            MaxHeight = 27,
            MinWidth = 88,
            Padding = new Thickness(10, 0, 10, 0),
            VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
            IsEnabled = false
        };
        _back.Click += (_, _) => { _step = Math.Max(0, _step - 1); Render(); };
        Grid.SetColumn(_back, 2);
        footer.Children.Add(_back);

        _next = new Button
        {
            Content = W("Next"),
            Style = footerStyle,
            Height = 27,
            MinHeight = 27,
            MaxHeight = 27,
            MinWidth = 88,
            Padding = new Thickness(10, 0, 10, 0),
            VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
            FontWeight = FontWeights.SemiBold
        };
        _next.Click += (_, _) => GoNext();
        Grid.SetColumn(_next, 4);
        footer.Children.Add(_next);

        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        header.Children.Add(new TextBlock
        {
            Text = "Update Express",
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(97, 97, 97)),
            Margin = new Thickness(0, 0, 0, 4)
        });
        _title = new TextBlock
        {
            FontSize = 16,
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
        _back.IsEnabled = _step > 0;
        _next.Content = _step >= 6
            ? (W("Finish"))
            : (W("Next"));
        _skip.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;

        switch (_step)
        {
            case 0:
                _title.Text = W("Keep Windows current — on your terms");
                _body.Text = W("Update Express helps keep this PC current. Defender signatures update continuously. Other updates download in the background and install only in the windows you choose.");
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
                var hours = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                hours.Children.Add(new TextBlock { Text = W("From"), VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                _activeStartClock = TimeClockCombos.Create(MaintenancePresentation.FormatActiveStored(_activeStart), new Thickness(0, 0, 12, 0));
                hours.Children.Add(_activeStartClock.Panel);
                hours.Children.Add(new TextBlock { Text = W("to"), VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                _activeEndClock = TimeClockCombos.Create(MaintenancePresentation.FormatActiveStored(_activeEnd));
                hours.Children.Add(_activeEndClock.Panel);
                hours.Children.Add(new TextBlock { Text = W(" (15 min)"), VerticalAlignment = System.Windows.VerticalAlignment.Center, Foreground = ShellChrome.TextSecondary, Margin = new Thickness(8, 0, 0, 0) });
                _content.Children.Add(hours);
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
                var d = new System.Windows.Controls.CheckBox
                {
                    Content = W("Drivers automatic (ask before install; firmware manual)"),
                    IsChecked = _drivers,
                    Margin = new Thickness(0, 8, 0, 8)
                };
                d.Checked += (_, _) => _drivers = true;
                d.Unchecked += (_, _) => _drivers = false;
                _content.Children.Add(d);
                var a = new System.Windows.Controls.CheckBox
                {
                    Content = W("Applications automatic (WinGet, ask before install)"),
                    IsChecked = _apps,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                a.Checked += (_, _) => _apps = true;
                a.Unchecked += (_, _) => _apps = false;
                _content.Children.Add(a);
                break;

            default:
                _title.Text = W("Summary");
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
                _content.Children.Add(new TextBlock
                {
                    Text = MaintenanceSetup.SummaryText(draft, _norwegian),
                    FontSize = 14,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 8, 0, 0),
                    LineHeight = 22
                });
                break;
        }
    }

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
        Margin = new Thickness(0, 12, 0, 0),
        Foreground = new SolidColorBrush(Color.FromRgb(16, 124, 65))
    };

    private UIElement ProfileRadio(string value, string label, string tip)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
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
        return panel;
    }

    private UIElement RebootRadio(string value, string label)
    {
        var radio = new System.Windows.Controls.RadioButton
        {
            Content = label,
            GroupName = "Reboot",
            IsChecked = _rebootChoice == value,
            Margin = new Thickness(0, 0, 0, 10)
        };
        radio.Checked += (_, _) => _rebootChoice = value;
        return radio;
    }

    private Button PresetButton(string label, Action apply)
    {
        var b = new Button
        {
            Content = label,
            Style = CreateFooterButtonStyle(),
            Height = 27,
            MinHeight = 27,
            MaxHeight = 27,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 0, 8, 6),
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        };
        b.Click += (_, _) => apply();
        return b;
    }

    private static Style CreateFooterButtonStyle()
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, Brushes.White));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(36, 36, 36))));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(229, 229, 229))));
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
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(243, 243, 243)), "ButtonBorder"));
        template.Triggers.Add(hover);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
        template.Triggers.Add(disabled);
        style.Setters.Add(new Setter(System.Windows.Controls.Control.TemplateProperty, template));
        return style;
    }
}
