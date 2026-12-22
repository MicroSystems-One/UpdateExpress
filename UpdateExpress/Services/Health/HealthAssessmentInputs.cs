using UpdateExpress.Models;
using UpdateExpress.Services.Security.Providers;

namespace UpdateExpress.Services.Health;

/// <summary>Optional live readings. Null means the collector did not run or could not finish.</summary>
internal sealed record HealthAssessmentInputs
{
    public required HealthStatusInputs Legacy { get; init; }
    public AntivirusReading? Antivirus { get; init; }
    public FirewallReading? Firewall { get; init; }
    public HealthSecurityFeatureReading? Features { get; init; }
    public VirtualMachineInfo? VirtualMachine { get; init; }
    public HealthBatteryReading? Battery { get; init; }
    public IReadOnlyList<HealthDiskSpaceReading>? DiskSpace { get; init; }
    public PcHardwareReader.Snapshot? Hardware { get; init; }
    public MachineIdentityReader.Identity? Machine { get; init; }
    public HealthNetworkSnapshot? Network { get; init; }
    public TimeSpan? Uptime { get; init; }
    public DateTime? LastBoot { get; init; }
    public DateTime? LastWindowsSearch { get; init; }
    public bool WindowsSearchFailed { get; init; }
    public bool Cancelled { get; init; }
    public bool CollectedExtended { get; init; }
    /// <summary>Language used to format memory and disk readings. Empty means English.</summary>
    public string Language { get; init; } = "en";
}
