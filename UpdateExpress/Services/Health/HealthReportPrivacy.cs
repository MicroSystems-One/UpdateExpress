namespace UpdateExpress.Services.Health;

internal static class HealthReportPrivacy
{
    internal const string Redacted = "—";

    internal static HealthAssessmentSnapshot Apply(HealthAssessmentSnapshot snapshot, HealthReportOptions options)
    {
        if (options.IncludeIdentifyingInformation)
            return FilterSections(snapshot, options);

        var identity = snapshot.Identity with
        {
            DeviceName = Redacted,
            MachineTag = Redacted,
            SerialNumber = Redacted,
            ProductNumber = Redacted,
            LocalIp = Redacted,
            WanIp = null,
            Isp = snapshot.Identity.Isp
        };

        var hardware = snapshot.Hardware;
        var network = snapshot.Internet?.Network;
        if (network is not null)
        {
            network = network with
            {
                LocalIp = Redacted,
                PublicIp = null,
                Gateway = Redacted,
                Dns = Redacted,
                Adapter = Redacted
            };
        }

        var internet = snapshot.Internet is null ? null : snapshot.Internet with { Network = network };
        var pc = snapshot.PcInfo is null ? null : RedactPc(snapshot.PcInfo);
        return FilterSections(snapshot with
        {
            Identity = identity,
            Hardware = hardware,
            Internet = internet,
            PcInfo = pc
        }, options);
    }

    internal static string FileName(HealthAssessmentSnapshot snapshot, HealthReportOptions options, string language)
    {
        string kind = options.Kind == HealthReportKind.Standard ? "Standard" : "Extended";
        string stamp = snapshot.GeneratedAt.ToString("yyyyMMdd-HHmmss");
        if (!options.IncludeIdentifyingInformation)
            return $"UpdateExpress-Helsesjekk-{kind}-{stamp}.pdf";
        string device = Sanitize(snapshot.Identity.DeviceName);
        return $"UpdateExpress-Helsesjekk-{device}-{kind}-{stamp}.pdf";
    }

    internal static string MetadataTitle(HealthReportOptions options, string language) =>
        options.Kind == HealthReportKind.Standard
            ? (language == "no" ? "UpdateExpress standard helserapport" : "UpdateExpress Standard Health Report")
            : (language == "no" ? "UpdateExpress utvidet helserapport" : "UpdateExpress Extended Health Report");

    private static HealthAssessmentSnapshot FilterSections(HealthAssessmentSnapshot snapshot, HealthReportOptions options)
    {
        var checks = snapshot.Checks.Where(c =>
        {
            if (!options.IncludeSecurity && c.Category == HealthCheckCategory.Security) return false;
            if (!options.IncludeHardware && c.Category == HealthCheckCategory.Hardware) return false;
            return true;
        }).ToList();

        return snapshot with
        {
            Checks = checks,
            Hardware = options.IncludeHardware ? snapshot.Hardware : null,
            HardwareReading = options.IncludeHardware ? snapshot.HardwareReading : null,
            Security = options.IncludeSecurity ? snapshot.Security : null,
            PcInfo = options.IncludeSystemInformation ? snapshot.PcInfo : null,
            Internet = options.IncludeInternetTest ? snapshot.Internet : null,
            Recommendations = options.IncludeRecommendations ? snapshot.Recommendations : Array.Empty<HealthRecommendationItem>()
        };
    }

    private static PcInfoSnapshot RedactPc(PcInfoSnapshot pc)
    {
        var sections = pc.Sections.Select(section => new PcInfoSection(
            section.TitleKey,
            section.Fields.Select(field => field.LabelKey is "Serial no." or "Product no." or "Device name" or "Local IP"
                ? field with { Value = Redacted }
                : field).ToList())).ToList();
        return pc with { Sections = sections };
    }

    private static string Sanitize(string value)
    {
        var chars = (value ?? "PC").Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray();
        return chars.Length == 0 ? "PC" : new string(chars);
    }
}
