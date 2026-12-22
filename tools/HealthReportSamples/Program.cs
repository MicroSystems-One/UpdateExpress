using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using UpdateExpress.Services.Security.Providers;

string output = args.Length > 0
    ? args[0]
    : Path.Combine(Path.GetTempPath(), "health-report-2.0");
Directory.CreateDirectory(output);

var samples = new[]
{
    new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 14),
    new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 15),
    new NetworkStabilitySample(NetworkStabilityPhase.DownloadLoad, true, 22),
    new NetworkStabilitySample(NetworkStabilityPhase.UploadLoad, true, 20)
};
var internet = NetworkInternetTest.Compose(samples, 180, 40, 1000, 1000);

var input = new HealthStatusInputs(
    DeviceName: "KONTOR-PC-ØST",
    LocalIp: "192.168.10.24",
    WanIp: "203.0.113.40",
    Defender: new DefenderState("green", "Updated", "Microsoft Defender is active and signatures are current.", DateTime.Now, DateTime.Now.AddHours(-8), "1.421.12.0"),
    FirewallProfiles: new Dictionary<string, bool?> { ["Domain"] = true, ["Private"] = true, ["Public"] = true },
    PendingUpdates: Array.Empty<UpdateEntry>(),
    ApplicationUpdateCount: 2,
    Drives: new[]
    {
        new DriveHealthInfo
        {
            DiskNumber = 0,
            Model = "Samsung SSD 980",
            Level = DriveHealthLevel.Good,
            HealthStatus = "Healthy",
            SmartStatusAvailable = true,
            SizeBytes = 512L * 1024 * 1024 * 1024,
            DriveLetters = "C:",
            MediaType = "SSD"
        }
    },
    InternetOk: true,
    InternetDetail: "The PC reached the internet over TCP 443.",
    OsSupport: new WindowsSupportReader.Result("Windows 11 Pro 24H2", "24H2", "supported", "Standard Microsoft servicing is scheduled through 13 October 2026. This does not confirm that security updates are installed or that the device is fully protected."),
    Windows11: null,
    WindowsInventoryKnown: true,
    ApplicationInventoryKnown: true,
    InternetTestResult: internet,
    InternetEmployeeCount: 3,
    IncludeInternetTest: true);

var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
{
    Legacy = input,
    CollectedExtended = true,
    Antivirus = new AntivirusReading
    {
        Succeeded = true,
        Defender = new DefenderStatus
        {
            AntivirusEnabled = true,
            RealTimeProtectionEnabled = true,
            ServiceEnabled = true,
            TamperProtected = true,
            CloudProtection = true,
            LastQuickScan = DateTime.Now.AddDays(-2),
            LastFullScan = DateTime.Now.AddDays(-9),
            RunningMode = "Normal",
            SignatureVersion = "1.421.12.0",
            SignaturesUpdated = DateTime.Now.AddHours(-8)
        },
        Products = new[] { new AntivirusProduct("Microsoft Defender Antivirus", null, true) }
    },
    VirtualMachine = new VirtualMachineInfo(false, "", "LENOVO 21A0", "sample"),
    DiskSpace = new[] { new HealthDiskSpaceReading("C:", 512L * 1024 * 1024 * 1024, 180L * 1024 * 1024 * 1024) },
    Battery = new HealthBatteryReading(true, 50000, 42000, 76, 210, null),
    Features = new HealthSecurityFeatureReading(true, true, 2, "Present", "On", true, true, true, true, true,
        "Running", "Running", new HealthPendingRebootReading(false, false, false), "None reported"),
    Hardware = new PcHardwareReader.Snapshot
    {
        ProcessorName = "Intel Core i7-1165G7",
        MemoryVisibleBytes = 16L * 1024 * 1024 * 1024,
        MemoryUsedBytes = 9L * 1024 * 1024 * 1024,
        CpuUsagePercent = 18,
        CpuUsagePercentSecond = 21,
        ThermalZones = new[] { new PcHardwareReader.ThermalZone("CPU", 47) },
        GpuAdapters = new[] { new PcHardwareReader.GpuAdapter("Intel Iris Xe", 52, 2400) },
        Fans = new[] { new PcHardwareReader.FanReading("CPU", 2100), new PcHardwareReader.FanReading("Intel Iris Xe", 2400) },
        Drives = new[] { new PcHardwareReader.DriveUse("C:", 512L * 1024 * 1024 * 1024, 332L * 1024 * 1024 * 1024) },
        Firmware = new[] { new PcHardwareReader.FirmwareItem("bios", "Lenovo", "N34ET48W", "2024-11-02") }
    },
    Machine = new MachineIdentityReader.Identity("Lenovo", "ThinkPad T14", "20W1", "PF123456", "KONTOR-PC-ØST"),
    Network = new HealthNetworkSnapshot("Wireless80211", "Wi-Fi", "866 Mbps", "802.11ax", "82 %",
        "192.168.10.1", "192.168.10.1", "192.168.10.24", "203.0.113.40", "Example ISP",
        true, true, false, 18, ""),
    Uptime = TimeSpan.FromHours(13) + TimeSpan.FromMinutes(20),
    LastBoot = DateTime.Now.AddHours(-13).AddMinutes(-20)
});

foreach (var language in new[] { "no", "en" })
{
    foreach (var kind in new[] { HealthReportKind.Standard, HealthReportKind.Extended })
    {
        var options = new HealthReportOptions
        {
            Kind = kind,
            IncludeInternetTest = true,
            IncludeIdentifyingInformation = true
        };
        string name = $"UpdateExpress-Helsesjekk-{(kind == HealthReportKind.Standard ? "Standard" : "Extended")}-{language}.pdf";
        string path = Path.Combine(output, name);
        HealthStatusPdfReport.Write(path, report, language, options);
        Console.WriteLine(path);
    }
}

var anonymous = new HealthReportOptions
{
    Kind = HealthReportKind.Standard,
    IncludeInternetTest = true,
    IncludeIdentifyingInformation = false
};
string anonPath = Path.Combine(output, "UpdateExpress-Helsesjekk-Standard-no-anonymous.pdf");
HealthStatusPdfReport.Write(anonPath, report, "no", anonymous);
Console.WriteLine(anonPath);
Console.WriteLine("Score=" + report.Assessment!.Score.SystemHealthScore);
Console.WriteLine("Coverage=" + report.Assessment.Score.CoveragePercent);
Console.WriteLine("Overall=" + report.Assessment.Score.OverallStatus);
