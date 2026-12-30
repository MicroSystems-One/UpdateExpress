using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>
/// Multi-step Installation / Repair options wizard.
/// Defaults match the product install screenshots (all-users, both, 8–16, Mon–Fri 17:00,
/// restart outside active hours, shortcuts + tray + Windows service).
/// </summary>
public sealed class InstallationOptionsWindow : Window
{
    private const int WeekdaysMask = 0b0011111; // Mon..Fri

    private readonly bool _norwegian;
    private readonly bool _repair;
    private int _page;

    private readonly System.Windows.Controls.RadioButton _current = new() { Margin = new Thickness(0, 6, 0, 4) };
    private readonly System.Windows.Controls.RadioButton _all = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly System.Windows.Controls.RadioButton _profilePrivate = new() { GroupName = "InstallProfile", Margin = new Thickness(0, 4, 0, 2) };
    private readonly System.Windows.Controls.RadioButton _profileBusiness = new() { GroupName = "InstallProfile", Margin = new Thickness(0, 4, 0, 2) };
    private readonly System.Windows.Controls.RadioButton _profileBoth = new() { GroupName = "InstallProfile", Margin = new Thickness(0, 4, 0, 2) };
    private readonly System.Windows.Controls.RadioButton _profileServer = new() { GroupName = "InstallProfile", Margin = new Thickness(0, 4, 0, 2) };
    private readonly TimeClockCombos _activeStart = TimeClockCombos.Create("08:00", new Thickness(0, 0, 12, 0));
    private readonly TimeClockCombos _activeEnd = TimeClockCombos.Create("16:00");
    private readonly System.Windows.Controls.CheckBox[] _dayBoxes = new System.Windows.Controls.CheckBox[7];
    private readonly TimeClockCombos _installTime = TimeClockCombos.Create("17:00", new Thickness(8, 0, 0, 0));
    private readonly System.Windows.Controls.RadioButton _rebootConfirm = new() { GroupName = "InstallReboot", Margin = new Thickness(0, 4, 0, 2) };
    private readonly System.Windows.Controls.RadioButton _rebootOutside = new() { GroupName = "InstallReboot", Margin = new Thickness(0, 4, 0, 2) };
    private readonly System.Windows.Controls.RadioButton _rebootOff = new() { GroupName = "InstallReboot", Margin = new Thickness(0, 4, 0, 8) };
    private readonly System.Windows.Controls.CheckBox _desktop = new() { IsChecked = true, Margin = new Thickness(0, 4, 0, 4) };
    private readonly System.Windows.Controls.CheckBox _menu = new() { IsChecked = true, Margin = new Thickness(0, 4, 0, 4) };
    private readonly System.Windows.Controls.CheckBox _taskbar = new() { IsChecked = true, Margin = new Thickness(0, 4, 0, 4) };
    private readonly System.Windows.Controls.CheckBox _agent = new() { IsChecked = true, Margin = new Thickness(0, 4, 0, 4) };
    private readonly System.Windows.Controls.CheckBox _service = new() { IsChecked = true, Margin = new Thickness(0, 4, 0, 4) };
    private readonly System.Windows.Controls.CheckBox _noUserWindowsUpdates = new() { IsChecked = false, Margin = new Thickness(0, 8, 0, 4) };
    private readonly TextBlock _serviceHint = new()
    {
        TextWrapping = TextWrapping.Wrap,
        FontSize = 14,
        Foreground = ShellChrome.TextSecondary,
        Margin = new Thickness(22, 0, 0, 8)
    };
    private readonly TextBlock _stepLabel = new()
    {
        FontSize = 14,
        Foreground = ShellChrome.TextSecondary,
        Margin = new Thickness(0, 0, 0, 10)
    };
    private readonly TextBlock _heading = new()
    {
        FontFamily = ShellChrome.DisplayFont,
        FontSize = 16,
        Foreground = ShellChrome.TextPrimary,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 0, 0, 4)
    };

    private readonly System.Windows.Controls.TextBox _machineTag = new()
    {
        MaxLength = MachineTag.MaxLength,
        Width = 280,
        Height = 28,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
        Margin = new Thickness(0, 0, 0, 4)
    };
    private readonly StackPanel _pageHost = new();
    private readonly Button _back = new();
    private readonly Button _next = new();
    private readonly Button _cancel = new();

    private string _profile = "both";
    private string _rebootChoice = "outsideActiveHours";
    private int _daysMask = WeekdaysMask;
    private readonly bool _server;
    private readonly bool _serverTestSwitch;
    private readonly UpdatePolicy? _saved;
    private bool _hosted;
    private Window? _promptOwner;

    /// <summary>Raised when a hosted clean-install wizard is cancelled. Repair still uses a separate dialog.</summary>
    internal event Action? HostCancelled;
    /// <summary>Raised when a hosted clean-install wizard is confirmed. Choices are already committed.</summary>
    internal event Action? HostConfirmed;
    internal int Page => _page;
    internal bool Hosted => _hosted;

    public bool AllUsers => _all.IsChecked == true;
    public bool DesktopShortcut => _desktop.IsChecked == true;
    public bool StartMenuShortcut => _menu.IsChecked == true;
    public bool TaskbarPin => _taskbar.IsChecked == true;
    public bool BackgroundAgent => _agent.IsChecked == true;
    public bool InstallWindowsService => _service.IsChecked == true;
    public bool InstallWindowsUpdatesWhenNoUserLoggedOn => _noUserWindowsUpdates.IsChecked == true;
    public string SetupProfile => _profile;
    public int ActiveHoursStart { get; private set; } = 8;
    public int ActiveHoursEnd { get; private set; } = 16;
    public int InstallDaysMask => _daysMask;
    public string InstallTime { get; private set; } = "17:00";
    public string RebootChoice => _rebootChoice;
    public string MachineTagValue => MachineTag.Normalize(_machineTag.Text);

    public InstallationOptionsWindow(bool repair)
        : this(repair, MaintenanceSetup.SetupTreatsThisMachineAsServer, MaintenanceSetup.ServerTestSwitchOn)
    {
    }

    /// <param name="saved">For Repair: the policy to start from; what is saved on this machine when left out.</param>
    internal InstallationOptionsWindow(
        bool repair, bool serverOs, bool serverTestSwitch, UpdatePolicy? saved = null, bool? norwegian = null, Window? host = null)
    {
        _server = serverOs;
        _serverTestSwitch = serverTestSwitch;
        _saved = saved;
        _repair = repair;
        _norwegian = norwegian ?? MaintenanceSetup.IsNorwegian();
        _hosted = host is not null;
        _promptOwner = host;
        Title = repair
            ? (AppLanguage.ForLanguage("Update Express – Repair options", _norwegian ? "no" : "en"))
            : (AppLanguage.ForLanguage("Update Express – Installation options", _norwegian ? "no" : "en"));
        AppIcon.Apply(this);
        Width = 680;
        Height = 680;
        MinWidth = 600;
        MinHeight = 560;
        ShellChrome.FitToWorkArea(this);
        ResizeMode = ResizeMode.CanResizeWithGrip;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShellChrome.ApplyWindow(this);
        if (!_hosted)
            RoundedWindowChrome.Apply(this);

        _machineTag.Text = MachineTag.Load();
        ApplyLocalizedLabels();
        BuildChrome(host);
        BuildDayBoxes();
        WireEvents();

        if (repair)
            SeedFromPolicy();
        else
            ApplyFreshInstallDefaults();

        RefreshScopeUi();
        ShowPage(0);
        if (host is not null)
            ApplyHostChrome(host);
    }

    private void BuildChrome(Window? host = null)
    {
        var root = new Grid { Margin = new Thickness(24, 20, 24, 20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(27) });
        if (host is null)
            Content = root;
        else
            RoundedWindowChrome.SetBody(host, root);

        Grid.SetRow(_heading, 0);
        root.Children.Add(_heading);
        Grid.SetRow(_stepLabel, 1);
        root.Children.Add(_stepLabel);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 0, 12)
        };
        Grid.SetRow(scroll, 2);
        scroll.Content = _pageHost;
        root.Children.Add(scroll);

        var buttons = new Grid
        {
            Height = 27,
            MinHeight = 27,
            MaxHeight = 27,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        Grid.SetRow(buttons, 3);

        StyleNavButton(_back, AppLanguage.ForLanguage("Back", _norwegian ? "no" : "en"));
        StyleNavButton(_next, AppLanguage.ForLanguage("Next", _norwegian ? "no" : "en"));
        StyleNavButton(_cancel, AppLanguage.ForLanguage("Cancel", _norwegian ? "no" : "en"));
        _next.IsDefault = true;
        _cancel.IsCancel = true;
        _back.Click += (_, _) => ShowPage(_page - 1);
        _next.Click += (_, _) => OnNext();
        _cancel.Click += (_, _) => CancelWizard();

        Grid.SetColumn(_back, 0);
        Grid.SetColumn(_next, 2);
        Grid.SetColumn(_cancel, 4);
        buttons.Children.Add(_back);
        buttons.Children.Add(_next);
        buttons.Children.Add(_cancel);
        root.Children.Add(buttons);
    }

    private void StyleNavButton(Button button, string content)
    {
        bool primary = ReferenceEquals(button, _next);
        button.Content = content;
        button.Width = 90;
        button.Height = 27;
        button.MinHeight = 27;
        button.MaxHeight = 27;
        button.Padding = new Thickness(8, 0, 8, 0);
        button.VerticalAlignment = VerticalAlignment.Stretch;
        button.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
        button.Background = primary ? ShellChrome.Accent : Brushes.White;
        button.Foreground = primary ? Brushes.White : ShellChrome.TextPrimary;
        button.BorderBrush = primary ? ShellChrome.Accent : ShellChrome.ButtonBorder;
        button.BorderThickness = new Thickness(1);
        button.FontFamily = ShellChrome.BodyFont;
        button.FontSize = 14;
        button.FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal;
        button.Cursor = System.Windows.Input.Cursors.Hand;
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
            Path = new PropertyPath(BackgroundProperty)
        });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
            Path = new PropertyPath(BorderBrushProperty)
        });
        border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
            Path = new PropertyPath(BorderThicknessProperty)
        });
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88));
        template.Triggers.Add(hover);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
        template.Triggers.Add(disabled);
        button.Template = template;
    }

    private void BuildDayBoxes()
    {
        var labels = MaintenanceSetup.DayLabelsEn.Select(day => AppLanguage.ForLanguage(day, _norwegian ? "no" : "en")).ToArray();
        for (int i = 0; i < 7; i++)
        {
            _dayBoxes[i] = new System.Windows.Controls.CheckBox
            {
                Content = labels[i],
                Margin = new Thickness(0, 0, 12, 6),
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }
    }

    private void WireEvents()
    {
        _all.Checked += (_, _) => RefreshScopeUi();
        _current.Checked += (_, _) => RefreshScopeUi();
        _rebootConfirm.Checked += (_, _) => _rebootChoice = "confirm";
        _rebootOutside.Checked += (_, _) => _rebootChoice = "outsideActiveHours";
        _rebootOff.Checked += (_, _) => _rebootChoice = "off";
        _service.Checked += (_, _) =>
        {
            _all.IsChecked = true;
            RefreshScopeUi();
        };
        _service.Unchecked += (_, _) => RefreshScopeUi();
    }

    private void ApplyLocalizedLabels()
    {
        _current.Content = AppLanguage.ForLanguage("Current user only", _norwegian ? "no" : "en");
        _all.Content = AppLanguage.ForLanguage("All users (administrator required)", _norwegian ? "no" : "en");
        _desktop.Content = AppLanguage.ForLanguage("Create desktop shortcut", _norwegian ? "no" : "en");
        _menu.Content = AppLanguage.ForLanguage("Create Start Menu shortcut", _norwegian ? "no" : "en");
        _taskbar.Content = AppLanguage.ForLanguage("Pin to taskbar (replace existing pin if present)", _norwegian ? "no" : "en");
        _agent.Content = AppLanguage.ForLanguage("Enable background monitoring at sign-in (current user)", _norwegian ? "no" : "en");
        _service.Content = AppLanguage.ForLanguage("Install as Windows service (machine / LocalSystem)", _norwegian ? "no" : "en");
        _serviceHint.Text = AppLanguage.ForLanguage("The “Update Express” service (internal name MicroSystemsUpdateExpress) runs background automation with system rights. UI and prompts stay in the user session via the tray agent. Explicit consent required.", _norwegian ? "no" : "en");
        _rebootConfirm.Content = AppLanguage.ForLanguage("Ask me before restarting", _norwegian ? "no" : "en");
        _rebootOutside.Content = AppLanguage.ForLanguage("Restart automatically outside active hours", _norwegian ? "no" : "en");
        _rebootOff.Content = AppLanguage.ForLanguage("I'll restart myself", _norwegian ? "no" : "en");
        _noUserWindowsUpdates.Content = AppLanguage.ForLanguage("Install Windows updates when no user is logged on", _norwegian ? "no" : "en");
    }

    private void ShowPage(int page)
    {
        _page = Math.Clamp(page, 0, 2);
        DetachReusablePageControls();
        _pageHost.Children.Clear();

        _heading.Text = _repair
            ? (AppLanguage.ForLanguage("Repair Update Express", _norwegian ? "no" : "en"))
            : (AppLanguage.ForLanguage("Install Update Express", _norwegian ? "no" : "en"));

        _stepLabel.Text = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            AppLanguage.ForLanguage("Step {0} of 3", _norwegian ? "no" : "en"),
            _page + 1);

        switch (_page)
        {
            case 0:
                _pageHost.Children.Add(Section("Installation scope"));
                _pageHost.Children.Add(_current);
                _pageHost.Children.Add(_all);
                _pageHost.Children.Add(Section("Profile"));
                _pageHost.Children.Add(ProfileTip(_profilePrivate, "private",
                    AppLanguage.ForLanguage("Private", _norwegian ? "no" : "en"),
                    AppLanguage.ForLanguage("Home use — softer evening window, ask before restart.", _norwegian ? "no" : "en")));
                _pageHost.Children.Add(ProfileTip(_profileBusiness, "business",
                    AppLanguage.ForLanguage("Business", _norwegian ? "no" : "en"),
                    AppLanguage.ForLanguage("Work PC — weekday hours, restart outside active hours.", _norwegian ? "no" : "en")));
                _pageHost.Children.Add(ProfileTip(_profileBoth, "both",
                    AppLanguage.ForLanguage("Both", _norwegian ? "no" : "en"),
                    AppLanguage.ForLanguage("Mixed — weekdays at 17:00, restart outside active hours.", _norwegian ? "no" : "en")));
                _pageHost.Children.Add(ProfileTip(_profileServer, MaintenanceSetup.ServerProfile,
                    AppLanguage.ForLanguage("Server", _norwegian ? "no" : "en"), MaintenanceSetup.ServerProfileTip(_norwegian)));
                if (_serverTestSwitch)
                    _pageHost.Children.Add(new TextBlock
                    {
                        Text = MaintenanceSetup.ServerTestSwitchNote(_norwegian),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 14,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(196, 43, 28)),
                        Margin = new Thickness(0, 4, 0, 8)
                    });
                var tagSection = Section("Tags");
                var tagHint = Hint(
                    AppLanguage.ForLanguage("Name of the person who uses the machine, or the place where the machine stands. Optional, max 20 characters.", _norwegian ? "no" : "en"));
                tagSection.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
                tagHint.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
                tagHint.TextAlignment = TextAlignment.Left;
                _pageHost.Children.Add(tagSection);
                _pageHost.Children.Add(tagHint);
                _pageHost.Children.Add(_machineTag);
                break;
            case 1:
                _pageHost.Children.Add(Section("Active hours"));
                _pageHost.Children.Add(Hint(
                    AppLanguage.ForLanguage("We avoid restarts in this period when possible.", _norwegian ? "no" : "en")));
                var hours = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                hours.Children.Add(Label(AppLanguage.ForLanguage("From", _norwegian ? "no" : "en")));
                hours.Children.Add(_activeStart.Panel);
                hours.Children.Add(Label(AppLanguage.ForLanguage("to", _norwegian ? "no" : "en")));
                hours.Children.Add(_activeEnd.Panel);
                hours.Children.Add(new TextBlock
                {
                    Text = AppLanguage.ForLanguage(" (15 min)", _norwegian ? "no" : "en"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = ShellChrome.TextSecondary,
                    Margin = new Thickness(8, 0, 0, 0)
                });
                _pageHost.Children.Add(hours);

                _pageHost.Children.Add(Section("Install window"));
                _pageHost.Children.Add(Hint(
                    AppLanguage.ForLanguage("Pick days and one clock time (hour + 15-minute steps). Defender still runs continuously.", _norwegian ? "no" : "en")));
                var days = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                foreach (var box in _dayBoxes) days.Children.Add(box);
                _pageHost.Children.Add(days);
                var timeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                timeRow.Children.Add(Label(AppLanguage.ForLanguage("Time", _norwegian ? "no" : "en")));
                timeRow.Children.Add(_installTime.Panel);
                _pageHost.Children.Add(timeRow);

                _pageHost.Children.Add(Section("If Windows requires a restart"));
                _pageHost.Children.Add(_rebootConfirm);
                _pageHost.Children.Add(_rebootOutside);
                _pageHost.Children.Add(_rebootOff);
                break;
            default:
                _pageHost.Children.Add(Section("Shortcuts and monitoring"));
                _pageHost.Children.Add(_desktop);
                _pageHost.Children.Add(_menu);
                _pageHost.Children.Add(_taskbar);
                _pageHost.Children.Add(_agent);
                _pageHost.Children.Add(_service);
                _pageHost.Children.Add(_serviceHint);
                _pageHost.Children.Add(_noUserWindowsUpdates);
                _pageHost.Children.Add(Hint(
                    AppLanguage.ForLanguage("Off by default. When on, the Windows service may install Windows updates the saved policy already allows while no user is logged on. Drivers and WinGet packages still wait for a signed-in user.", _norwegian ? "no" : "en")));
                _pageHost.Children.Add(Hint(
                    AppLanguage.ForLanguage("Existing Update Express shortcuts are replaced (not duplicated) so the icon and path always point at the current install folder.", _norwegian ? "no" : "en")));
                _pageHost.Children.Add(Hint(
                    AppLanguage.ForLanguage("All-users installation installs the app for everyone; the prompt agent is configured for the installing user. Windows service requires administrator. In Services it appears as “Update Express”.", _norwegian ? "no" : "en")));
                break;
        }

        _back.IsEnabled = _page > 0;
        _back.Visibility = _page > 0 ? Visibility.Visible : Visibility.Hidden;
        bool last = _page >= 2;
        _next.Content = last
            ? (_repair ? (AppLanguage.ForLanguage("Repair", _norwegian ? "no" : "en")) : (AppLanguage.ForLanguage("Install", _norwegian ? "no" : "en")))
            : (AppLanguage.ForLanguage("Next", _norwegian ? "no" : "en"));
    }

    private void DetachReusablePageControls()
    {
        Detach(_current);
        Detach(_all);
        Detach(_profilePrivate);
        Detach(_profileBusiness);
        Detach(_profileBoth);
        Detach(_profileServer);
        Detach(_machineTag);
        Detach(_activeStart.Panel);
        Detach(_activeEnd.Panel);
        Detach(_installTime.Panel);
        foreach (var box in _dayBoxes)
            Detach(box);
        Detach(_rebootConfirm);
        Detach(_rebootOutside);
        Detach(_rebootOff);
        Detach(_desktop);
        Detach(_menu);
        Detach(_taskbar);
        Detach(_agent);
        Detach(_service);
        Detach(_serviceHint);
        Detach(_noUserWindowsUpdates);
    }

    private static void Detach(FrameworkElement? element)
    {
        if (element is null) return;
        switch (element.Parent)
        {
            case System.Windows.Controls.Panel panel:
                panel.Children.Remove(element);
                break;
            case Decorator decorator when ReferenceEquals(decorator.Child, element):
                decorator.Child = null;
                break;
            case ContentControl content when ReferenceEquals(content.Content, element):
                content.Content = null;
                break;
        }
    }

    private void OnNext()
    {
        if (_page < 2)
        {
            if (_page == 1 && !TryValidateSchedule()) return;
            ShowPage(_page + 1);
            return;
        }

        if (!TryCommit()) return;
        if (_hosted)
        {
            HostConfirmed?.Invoke();
            return;
        }
        DialogResult = true;
    }

    private void ApplyHostChrome(Window host)
    {
        host.Title = Title;
        host.SizeToContent = SizeToContent.Manual;
        host.MinWidth = MinWidth;
        host.MinHeight = MinHeight;
        host.Width = Width;
        host.Height = Height;
        host.ResizeMode = ResizeMode;
        // Caption is already inside the host. Fit size and position so Neste and
        // Avbryt stay above the taskbar after the hosted steps open.
        ShellChrome.FitToWorkArea(host);
    }

    internal void GoToPage(int page) => ShowPage(page);

    internal void SetInstalling(bool installing)
    {
        _back.IsEnabled = !installing && _page > 0;
        _next.IsEnabled = !installing;
        _cancel.IsEnabled = !installing;
    }

    private void CancelWizard()
    {
        if (_hosted)
        {
            HostCancelled?.Invoke();
            return;
        }
        DialogResult = false;
    }

    private Window PromptOwner => _promptOwner ?? this;

    private TextBlock Section(string en) => new TextBlock
    {
        Text = AppLanguage.ForLanguage(en, _norwegian ? "no" : "en"),
        Margin = new Thickness(0, 10, 0, 4),
        FontSize = 14,
        FontWeight = FontWeights.SemiBold
    };

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 14,
        Foreground = ShellChrome.TextSecondary,
        Margin = new Thickness(0, 0, 0, 8)
    };

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 8, 0)
    };

    private UIElement ProfileTip(System.Windows.Controls.RadioButton radio, string value, string label, string tip)
    {
        radio.Content = label;
        radio.FontWeight = FontWeights.SemiBold;
        radio.Checked += (_, _) =>
        {
            _profile = value;
            ApplyProfileDefaultsToFields(value);
        };
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        panel.Children.Add(radio);
        panel.Children.Add(new TextBlock
        {
            Text = tip,
            FontSize = 14,
            Foreground = ShellChrome.TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(22, 0, 0, 0)
        });
        return panel;
    }

    /// <summary>Screenshot defaults for a fresh Install.</summary>
    private void ApplyFreshInstallDefaults()
    {
        _all.IsChecked = true;
        _current.IsChecked = false;
        _profile = "both";
        _profileBoth.IsChecked = true;
        _profilePrivate.IsChecked = false;
        _profileBusiness.IsChecked = false;
        _profileServer.IsChecked = false;
        _activeStart.SetHourMinute(8, 0);
        _activeEnd.SetHourMinute(16, 0);
        _daysMask = WeekdaysMask;
        for (int i = 0; i < 7; i++)
            _dayBoxes[i].IsChecked = MaintenanceSetup.HasDay(_daysMask, i);
        _installTime.SetClock("17:00");
        _rebootChoice = "outsideActiveHours";
        _rebootOutside.IsChecked = true;
        _rebootConfirm.IsChecked = false;
        _rebootOff.IsChecked = false;
        _desktop.IsChecked = true;
        _menu.IsChecked = true;
        _taskbar.IsChecked = true;
        _agent.IsChecked = true;
        _service.IsChecked = true;
        _noUserWindowsUpdates.IsChecked = false;

        if (_server)
        {
            _profile = MaintenanceSetup.ServerProfile;
            _profileBoth.IsChecked = false;
            _profileServer.IsChecked = true;
            ApplyProfileDefaultsToFields(_profile);
        }
    }

    private void SeedFromPolicy()
    {
        ApplyFreshInstallDefaults();
        var policy = _saved ?? UpdatePolicy.Load();
        policy.Normalize();
        if (!policy.SetupCompleted) return;

        if (!string.IsNullOrWhiteSpace(policy.SetupProfile))
            _profile = policy.SetupProfile.Trim().ToLowerInvariant();
        _activeStart.SetFromActiveStored(policy.WindowsAutomation.AutoReboot.ActiveHoursStart);
        _activeEnd.SetFromActiveStored(policy.WindowsAutomation.AutoReboot.ActiveHoursEnd);
        _daysMask = policy.InstallDaysMask == 0 ? WeekdaysMask : policy.InstallDaysMask;
        _installTime.SetClock(MaintenanceSetup.NormalizeTime(policy.InstallTime, "17:00"));
        if (!policy.WindowsAutomation.AutoReboot.Enabled) _rebootChoice = "off";
        else if (string.Equals(policy.WindowsAutomation.AutoReboot.Mode, "outsideActiveHours", StringComparison.OrdinalIgnoreCase))
            _rebootChoice = "outsideActiveHours";
        else _rebootChoice = "confirm";

        _profilePrivate.IsChecked = _profile == "private";
        _profileBusiness.IsChecked = _profile == "business";
        _profileBoth.IsChecked = _profile == "both";
        _profileServer.IsChecked = _profile == MaintenanceSetup.ServerProfile;
        if (_profilePrivate.IsChecked != true && _profileBusiness.IsChecked != true && _profileBoth.IsChecked != true &&
            _profileServer.IsChecked != true)
            _profileBoth.IsChecked = true;

        for (int i = 0; i < 7; i++)
            _dayBoxes[i].IsChecked = MaintenanceSetup.HasDay(_daysMask, i);

        _rebootConfirm.IsChecked = _rebootChoice == "confirm";
        _rebootOutside.IsChecked = _rebootChoice == "outsideActiveHours";
        _rebootOff.IsChecked = _rebootChoice == "off";
        _noUserWindowsUpdates.IsChecked = policy.InstallWindowsUpdatesWhenNoUserLoggedOn;
    }

    private void ApplyProfileDefaultsToFields(string profile)
    {
        var draft = new UpdatePolicy();
        draft.Normalize();
        MaintenanceSetup.ApplyProfileDefaults(draft, profile);
        _activeStart.SetFromActiveStored(draft.WindowsAutomation.AutoReboot.ActiveHoursStart);
        _activeEnd.SetFromActiveStored(draft.WindowsAutomation.AutoReboot.ActiveHoursEnd);
        _daysMask = draft.InstallDaysMask;
        _installTime.SetClock(MaintenanceSetup.NormalizeTime(draft.InstallTime));
        for (int i = 0; i < 7; i++)
            _dayBoxes[i].IsChecked = MaintenanceSetup.HasDay(_daysMask, i);
        if (!draft.WindowsAutomation.AutoReboot.Enabled) _rebootChoice = "off";
        else if (string.Equals(draft.WindowsAutomation.AutoReboot.Mode, "outsideActiveHours", StringComparison.OrdinalIgnoreCase))
            _rebootChoice = "outsideActiveHours";
        else _rebootChoice = "confirm";
        _rebootConfirm.IsChecked = _rebootChoice == "confirm";
        _rebootOutside.IsChecked = _rebootChoice == "outsideActiveHours";
        _rebootOff.IsChecked = _rebootChoice == "off";
    }

    private void RefreshScopeUi()
    {
        bool machine = _all.IsChecked == true;
        bool service = _service.IsChecked == true;
        if (service && !machine)
            _all.IsChecked = true;

        _agent.IsEnabled = true;
        _service.IsEnabled = true;
        _serviceHint.Foreground = (!machine && service) ? ShellChrome.Warning : ShellChrome.TextSecondary;
    }

    private bool TryValidateSchedule()
    {
        int mask = 0;
        for (int i = 0; i < 7; i++)
            if (_dayBoxes[i].IsChecked == true) mask |= 1 << i;
        if (mask == 0)
        {
            UiPrompt.Show(PromptOwner,
                AppLanguage.ForLanguage("Select at least one day.", _norwegian ? "no" : "en"),
                UiPrompt.NoticeCaption(Title), MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        string time = _installTime.GetClock();
        ActiveHoursStart = _activeStart.GetActiveStored();
        ActiveHoursEnd = _activeEnd.GetActiveStored();
        _daysMask = mask;
        InstallTime = time;
        return true;
    }

    private bool TryCommit()
    {
        if (!TryValidateSchedule()) return false;

        if (_service.IsChecked == true && _all.IsChecked != true)
            _all.IsChecked = true;

        if (_service.IsChecked == true)
        {
            var consent = UiPrompt.Show(PromptOwner,
                AppLanguage.ForLanguage("You chose to install Windows Update Express as a Windows service (LocalSystem).\n\nThe service can run background automation without a signed-in user. UI and prompts stay in the user session.\n\nIn the Services list it appears as “Update Express”.\n\nContinue?", _norwegian ? "no" : "en"),
                UiPrompt.NoticeCaption(Title), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (consent != MessageBoxResult.Yes)
                return false;
        }

        return true;
    }
}

