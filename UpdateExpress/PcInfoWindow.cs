using System.Windows;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>
/// Window wrapper around <see cref="PcInfoView"/> for tests and any remaining dialog callers.
/// The left-menu This PC page hosts the view in the main window.
/// </summary>
internal sealed class PcInfoWindow : Window
{
    private readonly PcInfoView _view;

    public PcInfoWindow(
        bool norwegian,
        MachineIdentityReader.Identity identity,
        string windowsVersion,
        string windowsBuild,
        string uptimeText,
        string uptimeTooltip,
        LocalNetworkReader.Info network,
        Func<PcHardwareReader.Snapshot>? hardwareReader = null)
    {
        _view = new PcInfoView(norwegian, identity, windowsVersion, windowsBuild, uptimeText, uptimeTooltip, network, hardwareReader);
        Title = AppLanguage.ForLanguage("This PC", norwegian ? "no" : "en");
        AppIcon.Apply(this);
        Width = 780;
        MinWidth = 700;
        MaxWidth = 920;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        ShowInTaskbar = false;
        ShellChrome.ApplyWindow(this);
        ShellChrome.OpenToContent(this);
        Content = _view;
        Loaded += (_, _) =>
        {
            if (HardwareLoaded) GrowToContent();
        };
        _view.Loaded += (_, _) =>
        {
            // Hardware rows arrive after the first layout.
        };
    }

    internal bool HardwareLoaded => _view.HardwareLoaded;

    private void GrowToContent()
    {
        SizeToContent = SizeToContent.Height;
        UpdateLayout();
        double limit = Math.Max(MinHeight, SystemParameters.WorkArea.Height - 8);
        if (ActualHeight > limit + 0.5)
        {
            SizeToContent = SizeToContent.Manual;
            Height = limit;
        }
    }
}
