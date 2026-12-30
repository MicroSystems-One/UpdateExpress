using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using UpdateExpress.Services;
using WpfBinding = System.Windows.Data.Binding;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;

namespace UpdateExpress;

public sealed class LauncherWindow : Window
{
    private static readonly SolidColorBrush PrimaryMuted = ShellChrome.Brush("#FFFFFF");
    private const string HomeTitle = "Windows Update Express – MicroSystems";

    private readonly StackPanel _homeRoot;
    private InstallationOptionsWindow? _hostedInstall;

    internal bool ShowingInstallWizard => _hostedInstall is not null;
    internal InstallationOptionsWindow? HostedInstallWizard => _hostedInstall;

    public LauncherWindow()
    {
        Title = HomeTitle;
        AppIcon.Apply(this);
        Width = 680;
        MinWidth = 640;
        MinHeight = 520;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShellChrome.ApplyWindow(this);
        RoundedWindowChrome.Apply(this);
        ShellChrome.FitToWorkArea(this);

        _homeRoot = BuildHome();
        Content = _homeRoot;

        Loaded += (_, _) => ShellChrome.FitToWorkArea(this);
        Closed += (_, _) => CloseHostedInstallWindow();
    }

    /// <summary>Show the clean-install steps in this same window.</summary>
    internal void BeginCleanInstall()
    {
        if (_hostedInstall is not null) return;
        var wizard = new InstallationOptionsWindow(
            repair: false,
            MaintenanceSetup.SetupTreatsThisMachineAsServer,
            MaintenanceSetup.ServerTestSwitchOn,
            saved: null,
            norwegian: null,
            host: this);
        wizard.HostCancelled += RestoreHome;
        wizard.HostConfirmed += FinishHostedInstall;
        _hostedInstall = wizard;
        // Chrome lives on this launcher. Close the unshown wizard so it does not keep the process alive.
        wizard.Close();
    }

    internal void RestoreHome()
    {
        CloseHostedInstallWindow();
        Title = HomeTitle;
        RoundedWindowChrome.SetBody(this, _homeRoot);
        Width = 680;
        MinWidth = 640;
        MinHeight = 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanResize;
        ShellChrome.FitToWorkArea(this);
    }

    /// <summary>Close this window after a finished install. Repair and uninstall keep their own flow.</summary>
    internal void CloseAfterInstallFinished() => Close();

    private void CloseHostedInstallWindow()
    {
        if (_hostedInstall is null) return;
        _hostedInstall.HostCancelled -= RestoreHome;
        _hostedInstall.HostConfirmed -= FinishHostedInstall;
        try { _hostedInstall.Close(); } catch { /* Already closed after hosting. */ }
        _hostedInstall = null;
    }

    private async void FinishHostedInstall()
    {
        var wizard = _hostedInstall;
        if (wizard is null) return;
        try
        {
            wizard.SetInstalling(true);
            await InstallationManager.InstallFromHostedWizardAsync(wizard);
            CloseAfterInstallFinished();
        }
        catch (Exception ex)
        {
            wizard.SetInstalling(false);
            UiPrompt.Show(this, ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private StackPanel BuildHome()
    {
        var root = new StackPanel { Margin = new Thickness(32, 28, 32, 28) };
        root.Children.Add(new TextBlock
        {
            Text = "Update Express",
            FontFamily = ShellChrome.DisplayFont,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = ShellChrome.TextPrimary,
            TextWrapping = TextWrapping.Wrap
        });
        root.Children.Add(new TextBlock
        {
            Text = AppLanguage.T("MicroSystems · Startup and maintenance"),
            FontSize = 14,
            Foreground = ShellChrome.TextSecondary,
            Margin = new Thickness(0, 6, 0, 2),
            TextWrapping = TextWrapping.Wrap
        });
        root.Children.Add(new TextBlock
        {
            Text = AppLanguage.Tf("Version {0}", ProductVersion.Display),
            FontSize = 14,
            Foreground = ShellChrome.TextSecondary,
            Margin = new Thickness(0, 0, 0, 22),
            TextWrapping = TextWrapping.Wrap
        });

        var grid = new UniformGrid { Columns = 2, Rows = 2 };
        root.Children.Add(grid);
        Add(grid, AppLanguage.T("▶  Run"), AppLanguage.T("Open Update Express"), primary: true, () =>
        {
            if (!ElevationHelper.IsElevated)
            {
                try { ElevationHelper.RestartElevated(); Close(); }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* User cancelled UAC. */ }
                catch (Exception ex) { UiPrompt.Show(AppLanguage.T("Could not request administrator privileges: ") + ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Error); }
                return;
            }
            new MainWindow().Show(); Close();
        });
        Add(grid, AppLanguage.T("↓  Install"), AppLanguage.T("Install Update Express"), primary: false, BeginCleanInstall);
        Add(grid, AppLanguage.T("⚒  Repair"), AppLanguage.T("Repair installation"), primary: false, () => InstallationManager.InstallOrRepair(true));
        Add(grid, AppLanguage.T("×  Uninstall"), AppLanguage.T("Remove application"), primary: false, () => InstallationManager.Uninstall());
        root.Children.Add(new TextBlock
        {
            Text = AppLanguage.T("No updates are installed automatically."),
            Margin = new Thickness(0, 10, 0, 0),
            Foreground = ShellChrome.TextSecondary,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap
        });
        return root;
    }

    private void Add(UniformGrid grid, string title, string subtitle, bool primary, Action action)
    {
        var button = new Button
        {
            Margin = new Thickness(0, 0, 12, 12),
            MinHeight = 112,
            Height = double.NaN,
            Padding = new Thickness(16, 18, 16, 18),
            Background = primary ? ShellChrome.Accent : ShellChrome.Card,
            Foreground = primary ? Brushes.White : ShellChrome.TextPrimary,
            BorderBrush = primary ? ShellChrome.Accent : ShellChrome.ButtonBorder,
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = WpfHorizontalAlignment.Center,
            VerticalContentAlignment = WpfVerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            Template = TileTemplate()
        };
        var stack = new StackPanel { HorizontalAlignment = WpfHorizontalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = primary ? Brushes.White : ShellChrome.TextPrimary,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 14,
            Foreground = primary ? PrimaryMuted : ShellChrome.TextSecondary,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        button.Content = stack;
        button.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception ex) { UiPrompt.Show(ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        grid.Children.Add(button);
    }

    private static ControlTemplate TileTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "Outer");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetBinding(Border.BackgroundProperty, new WpfBinding(nameof(Background)) { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new WpfBinding(nameof(BorderBrush)) { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderThicknessProperty, new WpfBinding(nameof(BorderThickness)) { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.PaddingProperty, new WpfBinding(nameof(Padding)) { RelativeSource = RelativeSource.TemplatedParent });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, WpfHorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, WpfVerticalAlignment.Center);
        presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        border.AppendChild(presenter);
        template.VisualTree = border;

        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.92, "Outer"));
        template.Triggers.Add(hover);
        return template;
    }
}

