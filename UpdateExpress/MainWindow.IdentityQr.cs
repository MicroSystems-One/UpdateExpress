using System.Windows;
using System.Windows.Media;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;

namespace UpdateExpress;

public partial class MainWindow
{
    private bool _cimIdentityReady;
    private string? _identityQrPayload;

    /// <summary>
    /// Identity QR on the Updates front page. Hidden until the CIM identity read finishes
    /// so the serial is not the empty ReadFast value. No health check is required.
    /// </summary>
    private void RefreshIdentityQr()
    {
        bool show = _cimIdentityReady && _shellPage == "updates";
        if (IdentityQrHost is not null)
            IdentityQrHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || IdentityQrImage is null)
            return;

        try
        {
            var network = LocalNetworkReader.Read();
            var os = WindowsSupportReader.Read();
            _identityQrPayload = IdentityQrPayload.Build(
                IdentityQrPayload.FromLive(_machineIdentity, network.LocalIp, os.Name));
            ShowIdentityQrImage(IdentityQrImage, _identityQrPayload, enlarged: false);
            IdentityQrImage.ToolTip = Ui("Click the QR code to enlarge it for scanning.");
            if (IdentityQrCaption is not null)
                IdentityQrCaption.Text = Ui("PC identity QR");
        }
        catch
        {
            _identityQrPayload = null;
            IdentityQrImage.Source = null;
            if (IdentityQrHost is not null)
                IdentityQrHost.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowIdentityQrImage(System.Windows.Controls.Image image, string payload, bool enlarged)
    {
        var dpi = VisualTreeHelper.GetDpi(image.IsLoaded ? image : this);
        int modules = HealthQrCode.Modules(payload).GetLength(0);
        double maxDip = enlarged
            ? Math.Max(320, SystemParameters.WorkArea.Width * 0.8)
            : 148;
        int ppm = HealthQrCode.ChoosePixelsPerModule(
            modules,
            dpi.DpiScaleX,
            maxDip,
            enlarged ? HealthQrCode.EnlargedPixelsPerModule : HealthQrCode.PreferredPixelsPerModule);
        var bitmap = HealthQrCode.ToBitmap(payload, ppm, dpi.DpiScaleX);
        image.Source = bitmap;
        image.Width = HealthQrCode.DisplayDip(modules, ppm, dpi.DpiScaleX);
        image.Height = image.Width;
        image.Stretch = Stretch.None;
    }

    private void IdentityQr_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (string.IsNullOrEmpty(_identityQrPayload)) return;
        var image = new System.Windows.Controls.Image
        {
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
            Stretch = Stretch.None
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        var window = new Window
        {
            Title = Ui("PC identity QR"),
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            Background = Brushes.White,
            Content = new System.Windows.Controls.Border
            {
                Padding = new Thickness(16),
                Child = image
            }
        };
        window.Loaded += (_, _) => ShowIdentityQrImage(image, _identityQrPayload, enlarged: true);
        window.ShowDialog();
    }
}
