namespace UpdateExpress.Services;

/// <summary>Left-menu internet status. The connected probe is shown as OK.</summary>
internal static class SidebarInternetStatus
{
    public static string Line(string probeMessage, string? language)
    {
        string status = string.Equals(probeMessage, "Connected", StringComparison.Ordinal)
            ? "OK"
            : AppLanguage.ForLanguage(probeMessage, language);
        return AppLanguage.ForLanguage("Internet: ", language) + status;
    }
}
