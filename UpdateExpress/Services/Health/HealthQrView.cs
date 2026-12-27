namespace UpdateExpress.Services.Health;

/// <summary>In-app health-report QR visibility. The finished report opens with the code closed.</summary>
internal static class HealthQrView
{
    internal const string ShowButtonKey = "Show QR code";
    internal const string HideButtonKey = "Hide QR code";

    internal static bool ClosedByDefault => true;

    internal static string ButtonKey(bool qrVisible) =>
        qrVisible ? HideButtonKey : ShowButtonKey;

    internal static bool Toggle(bool qrVisible) => !qrVisible;
}
