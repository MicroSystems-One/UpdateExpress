using UpdateExpress.Services.Security.Providers;

namespace UpdateExpress.Services.Health;

/// <summary>Collects the extra read-only inputs for Health Report 2.0. A failed reader never stops the rest.</summary>
internal static class HealthLiveCollector
{
    internal static async Task<HealthAssessmentInputs> CollectAsync(
        HealthStatusInputs legacy,
        MachineIdentityReader.Identity machine,
        string? isp,
        CancellationToken cancellationToken)
    {
        AntivirusReading? antivirus = null;
        FirewallReading? firewall = null;
        HealthSecurityFeatureReading? features = null;
        HealthBatteryReading? battery = null;
        IReadOnlyList<HealthDiskSpaceReading>? disks = null;
        PcHardwareReader.Snapshot? hardware = null;
        HealthNetworkSnapshot? network = null;
        VirtualMachineInfo? vm = null;

        try { antivirus = await AntivirusReader.ReadAsync(cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch { antivirus = AntivirusReading.Failed("Antivirus read failed."); }

        try { firewall = await FirewallReader.ReadAsync(cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch { firewall = FirewallReading.Failed("Firewall read failed."); }

        try { features = await Task.Run(HealthSecurityReaders.ReadSecurityFeatures, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch { features = null; }

        try { battery = await Task.Run(HealthSecurityReaders.ReadBattery, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch { battery = new(false, null, null, null, null, "Battery read failed."); }

        cancellationToken.ThrowIfCancellationRequested();
        try { disks = HealthSecurityReaders.ReadDiskSpace(); }
        catch { disks = Array.Empty<HealthDiskSpaceReading>(); }

        try { hardware = await Task.Run(PcHardwareReader.Read, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch { hardware = null; }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            network = HealthSecurityReaders.ReadNetwork(legacy.LocalIp, legacy.WanIp, isp);
            var dns = HealthSecurityReaders.MeasureDnsResponseMs();
            if (network is not null)
                network = network with { DnsResponseMs = dns };
        }
        catch { network = null; }

        try { vm = VirtualMachineDetectionService.Detect(machine.Manufacturer, machine.Model); }
        catch { vm = new(null, "", "Detection failed.", "registry"); }

        TimeSpan? uptime = null;
        DateTime? boot = null;
        try
        {
            uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
            boot = DateTime.Now - uptime;
        }
        catch { }

        DateTime? lastSearch = null;
        try
        {
            if (UpdateExpress.Services.Security.WindowsUpdateSearchMemory.Last is { } search)
                lastSearch = search.SearchedAt.LocalDateTime;
        }
        catch { }

        cancellationToken.ThrowIfCancellationRequested();
        return new HealthAssessmentInputs
        {
            Legacy = legacy,
            Antivirus = antivirus,
            Firewall = firewall,
            Features = features,
            VirtualMachine = vm,
            Battery = battery,
            DiskSpace = disks,
            Hardware = hardware,
            Machine = machine,
            Network = network,
            Uptime = uptime,
            LastBoot = boot,
            LastWindowsSearch = lastSearch,
            CollectedExtended = true
        };
    }
}
