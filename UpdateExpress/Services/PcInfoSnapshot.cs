namespace UpdateExpress.Services;

/// <summary>One labeled value on the Helsesjekk PC-information page.</summary>
internal sealed record PcInfoField(string LabelKey, string Value);

/// <summary>One section (Windows version / Device / Hardware / Network) on page 1.</summary>
internal sealed record PcInfoSection(string TitleKey, IReadOnlyList<PcInfoField> Fields);

/// <summary>
/// Snapshot of the same PC information shown in <see cref="PcInfoWindow"/>,
/// ready for the Helsesjekk report UI and PDF without re-querying mid-render.
/// </summary>
internal sealed record PcInfoSnapshot(
    string WindowsVersion,
    string WindowsBuild,
    IReadOnlyList<PcInfoSection> Sections)
{
    internal static PcInfoSnapshot Build(
        MachineIdentityReader.Identity identity,
        string windowsVersion,
        string windowsBuild,
        string uptimeText,
        LocalNetworkReader.Info network,
        PcHardwareReader.Display hardware)
    {
        string manufacturerModel = Combine(identity.Manufacturer, identity.Model);
        var sections = new List<PcInfoSection>
        {
            new("Windows version", new[]
            {
                new PcInfoField("Windows version", Blank(windowsVersion)),
                new PcInfoField("Build / number", Blank(windowsBuild))
            }),
            new("Device", new[]
            {
                new PcInfoField("Manufacturer/model no.", Blank(manufacturerModel)),
                new PcInfoField("Product no.", Blank(identity.Product)),
                new PcInfoField("Serial no.", Blank(identity.Serial)),
                new PcInfoField("Device name", Blank(identity.DeviceName)),
                new PcInfoField("Uptime", Blank(uptimeText))
            }),
            new("Hardware", BuildHardwareFields(hardware)),
            new("Network", new[]
            {
                new PcInfoField("Local IP", Blank(network.LocalIp)),
                new PcInfoField("Subnet mask", Blank(network.SubnetMask)),
                new PcInfoField("Gateway", Blank(network.Gateway)),
                new PcInfoField("Primary DNS", Blank(network.PrimaryDns)),
                new PcInfoField("Secondary DNS", Blank(network.SecondaryDns))
            })
        };

        return new(Blank(windowsVersion), Blank(windowsBuild), sections);
    }

    private static IReadOnlyList<PcInfoField> BuildHardwareFields(PcHardwareReader.Display hardware)
    {
        var fields = new List<PcInfoField>
        {
            new("Processor", hardware.Processor.Value),
            new("Memory", hardware.Memory.Value),
            new("Local storage", hardware.Storage.Value),
            new("CPU temperature", hardware.CpuTemperature.Value),
            new("GPU temperature", hardware.GpuTemperature.Value),
            new("Fan RPM", hardware.FanRpm?.Value ?? "Not available"),
            new("CPU usage", hardware.CpuUsage?.Value ?? "Not available"),
            new("Memory usage", hardware.MemoryUsage?.Value ?? "Not available"),
            new("Disk usage", hardware.DiskUsage?.Value ?? "Not available"),
            new("Disk space", hardware.DiskSpace?.Value ?? "Not available")
        };
        foreach (var line in hardware.Firmware)
            fields.Add(new(NormalizeFirmwareLabel(line.Label), line.Row.Value));
        return fields;
    }

    /// <summary>Describe() may already localize disk/firmware labels; keep English keys for UiStrings.</summary>
    private static string NormalizeFirmwareLabel(string label) => label switch
    {
        "Harddisk" or "Hard drive" => "Hard drive",
        "Fastvare" or "Firmware" => "Firmware",
        _ => label
    };

    private static string Combine(string manufacturer, string model)
    {
        bool hasManufacturer = !string.IsNullOrWhiteSpace(manufacturer) && manufacturer != "—";
        bool hasModel = !string.IsNullOrWhiteSpace(model) && model != "—";
        if (hasManufacturer && hasModel) return $"{manufacturer.Trim()} {model.Trim()}";
        if (hasManufacturer) return manufacturer.Trim();
        if (hasModel) return model.Trim();
        return "—";
    }

    private static string Blank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
}

/// <summary>Ordered Helsesjekk report pages. Internet is last and optional.</summary>
internal enum HealthReportPage
{
    PcInfo = 1,
    Status = 2,
    InternetTest = 3
}

/// <summary>Page order helpers for UI, print, and PDF.</summary>
internal static class HealthReportPages
{
    internal static IReadOnlyList<HealthReportPage> Order(bool includeInternetTest) =>
        includeInternetTest
            ? new[] { HealthReportPage.PcInfo, HealthReportPage.Status, HealthReportPage.InternetTest }
            : new[] { HealthReportPage.PcInfo, HealthReportPage.Status };

    internal static string TitleKey(HealthReportPage page) => page switch
    {
        HealthReportPage.PcInfo => "PC information",
        HealthReportPage.Status => "Health Check status",
        HealthReportPage.InternetTest => "Internet test",
        _ => "Health Check status"
    };
}
