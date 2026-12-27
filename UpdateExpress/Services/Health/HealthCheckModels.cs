namespace UpdateExpress.Services.Health;

/// <summary>Standardized health-check status. Missing information is never Healthy.</summary>
internal enum HealthCheckStatus
{
    Healthy,
    Warning,
    Critical,
    NotChecked,
    NotAvailable,
    NotApplicable,
    Information
}

internal enum HealthCheckSeverity
{
    None,
    Low,
    Medium,
    High,
    Critical
}

internal enum HealthCheckCategory
{
    Security,
    WindowsUpdates,
    Hardware,
    ApplicationUpdates,
    DriversFirmware,
    Internet,
    System
}

internal enum HealthCheckApplicability
{
    Applicable,
    NotApplicable,
    VirtualMachineAdjusted
}

internal enum HealthClassification
{
    NotCalculated,
    Preliminary,
    Optimal,
    Good,
    FollowUp,
    ActionRequired,
    Critical
}

internal enum HealthOverallStatus
{
    NotCalculated,
    CheckIncomplete,
    Optimal,
    Good,
    FollowUp,
    ActionRequired,
    Critical
}

internal enum HealthRecommendationKind
{
    CriticalAction,
    RecommendedAction,
    Preventive,
    Information
}

internal enum HealthReportKind
{
    Standard,
    Extended
}

/// <summary>One control result shared by the in-app check and every PDF type.</summary>
internal sealed record HealthCheckResult
{
    public required string Id { get; init; }
    public required HealthCheckCategory Category { get; init; }
    public required string DisplayNameKey { get; init; }
    public HealthCheckStatus Status { get; init; } = HealthCheckStatus.NotChecked;
    public HealthCheckSeverity Severity { get; init; } = HealthCheckSeverity.None;
    public string MeasuredValue { get; init; } = "";
    public string ExpectedValue { get; init; } = "";
    public string DescriptionKey { get; init; } = "";
    public object[]? DescriptionArgs { get; init; }
    public string? RecommendationKey { get; init; }
    public object[]? RecommendationArgs { get; init; }
    public string DataSource { get; init; } = "";
    public DateTime LastChecked { get; init; }
    public HealthCheckApplicability Applicability { get; init; } = HealthCheckApplicability.Applicable;
    /// <summary>Relative weight inside the category. Information and NotApplicable checks use 0.</summary>
    public double ScoreWeight { get; init; }
    public string? ErrorInformation { get; init; }
    public bool ConfirmedCritical { get; init; }

    internal bool IsApplicable =>
        Applicability != HealthCheckApplicability.NotApplicable
        && Status != HealthCheckStatus.NotApplicable
        && Status != HealthCheckStatus.Information
        && ScoreWeight > 0;

    internal bool IsCompleted =>
        Status is HealthCheckStatus.Healthy or HealthCheckStatus.Warning or HealthCheckStatus.Critical;

    internal double? ScoreFraction => Status switch
    {
        HealthCheckStatus.Healthy => 1.0,
        HealthCheckStatus.Warning => HealthScorePolicy.WarningFraction,
        HealthCheckStatus.Critical => 0.0,
        _ => null
    };
}

internal sealed record HealthRecommendationItem(
    HealthRecommendationKind Kind,
    string Key,
    object[]? Args,
    IReadOnlyList<string> CheckIds);

internal sealed record HealthCategorySummary(
    HealthCheckCategory Category,
    double Weight,
    int? Score,
    int Healthy,
    int Warning,
    int Critical,
    int Incomplete,
    int Applicable);

internal sealed record HealthScoreResult(
    int? SystemHealthScore,
    double CoveragePercent,
    int CompletedCount,
    int RelevantCount,
    HealthClassification Classification,
    HealthOverallStatus OverallStatus,
    bool CriticalOverride,
    IReadOnlyList<string> CriticalOverrideIds,
    IReadOnlyList<HealthCategorySummary> Categories);

internal sealed record HealthMachineIdentity(
    string DeviceName,
    string Manufacturer,
    string Model,
    string ProductNumber,
    string SerialNumber,
    string WindowsVersion,
    string WindowsBuild,
    string Architecture,
    bool IsVirtual,
    string VirtualizationPlatform,
    string DeviceTypeKey,
    string LocalIp,
    string? WanIp,
    string? Isp,
    string MachineTag);

internal sealed record HealthHardwareSnapshot(
    string ProcessorName,
    int? ProcessorCores,
    int? LogicalProcessors,
    double? CpuUsagePercent,
    double? CpuTemperatureC,
    long? MemoryTotalBytes,
    long? MemoryUsedBytes,
    long? MemoryAvailableBytes,
    IReadOnlyList<HealthStorageDevice> Storage,
    HealthBatteryInfo? Battery,
    string BiosVersion,
    string BiosDate,
    TimeSpan? Uptime,
    DateTime? LastBoot,
    double? GpuTemperatureC = null,
    string FanRpm = "",
    string MemoryUsage = "",
    string DiskUsage = "",
    string DiskSpace = "");

internal sealed record HealthStorageDevice(
    string Name,
    string Manufacturer,
    string Model,
    string MediaType,
    long TotalBytes,
    long? UsedBytes,
    long? FreeBytes,
    double? FreePercent,
    string ReportedHealth,
    string OperationalStatus,
    string SmartSummary,
    double? TemperatureC,
    int? RemainingLifePercent,
    int? PowerOnHours,
    long? MediaErrors,
    bool IsVirtual,
    bool IsSystemDisk,
    string BusType = "");

internal sealed record HealthBatteryInfo(
    bool Present,
    int? DesignCapacity,
    int? FullChargeCapacity,
    int? CurrentChargePercent,
    int? CycleCount,
    double? HealthPercent);

internal sealed record HealthSecuritySnapshot(
    string AntivirusProduct,
    string AntivirusStatus,
    bool? RealTimeProtection,
    string SignatureVersion,
    DateTime? SignatureUpdated,
    DateTime? LastCheck,
    string DefenderMode,
    bool? TamperProtection,
    bool? CloudProtection,
    DateTime? LastQuickScan,
    DateTime? LastFullScan,
    IReadOnlyDictionary<string, bool?> FirewallProfiles,
    string ActiveFirewallProfile,
    string FirewallProduct,
    bool? SecureBoot,
    string TpmVersion,
    string TpmStatus,
    string BitLockerStatus,
    bool? SmartScreen,
    bool? Uac,
    bool? MemoryIntegrity,
    bool? VirtualizationBasedSecurity,
    bool? CredentialGuard,
    string WindowsUpdateService,
    string SecurityCenterService,
    bool? PendingReboot,
    string WindowsEdition,
    string WindowsRelease,
    string SupportStatus,
    string SupportEnd,
    string EsuStatus,
    string InsiderStatus);

internal sealed record HealthNetworkSnapshot(
    string ConnectionType,
    string Adapter,
    string LinkSpeed,
    string WifiStandard,
    string WifiSignal,
    string Gateway,
    string Dns,
    string LocalIp,
    string? PublicIp,
    string? Isp,
    bool? Ipv4,
    bool? Ipv6,
    bool? Vpn,
    double? DnsResponseMs,
    string ExpectedSpeed);

internal sealed record HealthInternetSnapshot(
    InternetSpeedAssessment Assessment,
    HealthNetworkSnapshot? Network,
    DateTime MeasuredAt,
    string Duration,
    string Server);

/// <summary>One consistent snapshot for UI, PDF, recommendations, and future history.</summary>
internal sealed record HealthAssessmentSnapshot
{
    public required HealthMachineIdentity Identity { get; init; }
    public required IReadOnlyList<HealthCheckResult> Checks { get; init; }
    public required HealthScoreResult Score { get; init; }
    public required IReadOnlyList<HealthRecommendationItem> Recommendations { get; init; }
    public DateTime GeneratedAt { get; init; }
    public string ReportId { get; init; } = "";
    public string AppVersion { get; init; } = "";
    public HealthHardwareSnapshot? Hardware { get; init; }
    public HealthSecuritySnapshot? Security { get; init; }
    public HealthInternetSnapshot? Internet { get; init; }
    public PcInfoSnapshot? PcInfo { get; init; }
    /// <summary>The single hardware read used for this health refresh.</summary>
    public PcHardwareReader.Snapshot? HardwareReading { get; init; }
    public bool Cancelled { get; init; }
    public bool UsedFreshCheck { get; init; } = true;
    public IReadOnlyList<string> Limitations { get; init; } = Array.Empty<string>();
}

internal sealed class HealthReportOptions
{
    public HealthReportKind Kind { get; set; } = HealthReportKind.Extended;
    public bool IncludeSystemInformation { get; set; } = true;
    public bool IncludeSecurity { get; set; } = true;
    public bool IncludeHardware { get; set; } = true;
    public bool IncludeInternetTest { get; set; }
    public bool IncludeRecommendations { get; set; } = true;
    public bool IncludeIdentifyingInformation { get; set; } = true;
    public bool RunFreshHealthCheck { get; set; }
}

/// <summary>Central, configurable thresholds and category weights for Health Score 2.0.</summary>
internal static class HealthScorePolicy
{
    public const double SecurityWeight = 0.35;
    public const double WindowsUpdatesWeight = 0.25;
    public const double HardwareWeight = 0.20;
    public const double ApplicationUpdatesWeight = 0.10;
    public const double DriversFirmwareWeight = 0.10;

    public const double WarningFraction = 0.50;

    public const int OptimalMin = 95;
    public const int GoodMin = 80;
    public const int FollowUpMin = 60;
    public const int ActionRequiredMin = 40;

    public const double SystemDiskHealthyFreePercent = 20;
    public const double SystemDiskWarningFreePercent = 10;
    public const long SystemDiskWarningFreeBytes = 10L * 1024 * 1024 * 1024;

    public const double TemperatureWarningC = 85;
    public const double TemperatureCriticalC = 95;
    public const int FanLowRpm = 500;
    public const double UsageSustainedHighPercent = 90;
    /// <summary>A later refresh must be separated from the previous refresh by at least this long.</summary>
    public static readonly TimeSpan UsageRefreshSeparation = TimeSpan.FromSeconds(5);

    public const int CoverageCompletePercent = 100;

    public static double CategoryWeight(HealthCheckCategory category) => category switch
    {
        HealthCheckCategory.Security => SecurityWeight,
        HealthCheckCategory.WindowsUpdates => WindowsUpdatesWeight,
        HealthCheckCategory.Hardware => HardwareWeight,
        HealthCheckCategory.ApplicationUpdates => ApplicationUpdatesWeight,
        HealthCheckCategory.DriversFirmware => DriversFirmwareWeight,
        _ => 0
    };
}

internal static class HealthStatusPresentation
{
    public static string StatusKey(HealthCheckStatus status) => status switch
    {
        HealthCheckStatus.Healthy => "Healthy",
        HealthCheckStatus.Warning => "Should be followed up",
        HealthCheckStatus.Critical => "Requires action",
        HealthCheckStatus.NotChecked => "Not checked",
        HealthCheckStatus.NotAvailable => "Not available",
        HealthCheckStatus.NotApplicable => "Not applicable",
        HealthCheckStatus.Information => "Information",
        _ => "Not checked"
    };

    public static string ColorHex(HealthCheckStatus status) => status switch
    {
        HealthCheckStatus.Healthy => "#107C41",
        HealthCheckStatus.Warning => "#CA5010",
        HealthCheckStatus.Critical => "#C42B1C",
        HealthCheckStatus.Information => "#005FB8",
        _ => "#8A8A8A"
    };

    public static string ClassificationKey(HealthClassification classification) => classification switch
    {
        HealthClassification.Preliminary => "Preliminary result",
        HealthClassification.Optimal => "Optimal",
        HealthClassification.Good => "Good",
        HealthClassification.FollowUp => "Should be followed up",
        HealthClassification.ActionRequired => "Requires action",
        HealthClassification.Critical => "Critical",
        _ => "Not calculated"
    };

    public static string OverallKey(HealthOverallStatus status) => status switch
    {
        HealthOverallStatus.Optimal => "Optimal",
        HealthOverallStatus.Good => "Good",
        HealthOverallStatus.FollowUp => "Should be followed up",
        HealthOverallStatus.ActionRequired => "Requires action",
        HealthOverallStatus.Critical => "Critical",
        HealthOverallStatus.CheckIncomplete => "Check not complete",
        _ => "Not calculated"
    };

    public static HealthStatusLevel ToLegacyLevel(HealthCheckStatus status) => status switch
    {
        HealthCheckStatus.Healthy => HealthStatusLevel.Good,
        HealthCheckStatus.Warning => HealthStatusLevel.Warning,
        HealthCheckStatus.Critical => HealthStatusLevel.Critical,
        _ => HealthStatusLevel.Unknown
    };

    /// <summary>Grade word for an activity rating of 1–5. Does not change the rating.</summary>
    public static string ActivityWord(int rating) => rating switch
    {
        5 => "Very good",
        4 => "Good",
        3 => "Satisfactory",
        2 => "Limited",
        _ => "Poor"
    };

    /// <summary>
    /// Activity ratings reuse the health-check status palette:
    /// 5/5 and 4/5 Healthy, 3/5 and 2/5 Warning, 1/5 Critical.
    /// </summary>
    public static string ActivityColorHex(int rating) => ColorHex(rating switch
    {
        >= 4 => HealthCheckStatus.Healthy,
        >= 2 => HealthCheckStatus.Warning,
        _ => HealthCheckStatus.Critical
    });
}
