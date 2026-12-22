using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text.Json;
using Microsoft.Win32;
using UpdateExpress.Services.Security;
using UpdateExpress.Services.Security.Providers;

namespace UpdateExpress.Services.Health;

internal sealed record HealthBatteryReading(
    bool Present,
    int? DesignCapacity,
    int? FullChargeCapacity,
    int? CurrentChargePercent,
    int? CycleCount,
    string? Error);

internal sealed record HealthDiskSpaceReading(
    string Name,
    long TotalBytes,
    long FreeBytes);

internal sealed record HealthPendingRebootReading(
    bool? WindowsUpdate,
    bool? Servicing,
    bool? FileOperations);

internal sealed record HealthSecurityFeatureReading(
    bool? SecureBoot,
    bool SecureBootReadable,
    int? TpmVersion,
    string TpmStatus,
    string BitLockerStatus,
    bool? SmartScreen,
    bool? Uac,
    bool? MemoryIntegrity,
    bool? Vbs,
    bool? CredentialGuard,
    string WindowsUpdateService,
    string SecurityCenterService,
    HealthPendingRebootReading Reboot,
    string InsiderStatus);

/// <summary>Read-only collectors used by the health check. Failures stay unavailable.</summary>
internal static class HealthSecurityReaders
{
    internal static HealthBatteryReading ReadBattery()
    {
        try
        {
            const string script =
                SecurityPowerShell.Utf8Output +
                "$b=@(Get-CimInstance -ClassName Win32_Battery); " +
                "$full=$null; $design=$null; $cycle=$null; " +
                "try { $full=(Get-CimInstance -Namespace root/wmi -ClassName BatteryFullChargedCapacity | Select-Object -First 1).FullChargedCapacity } catch {}; " +
                "try { $design=(Get-CimInstance -Namespace root/wmi -ClassName BatteryStaticData | Select-Object -First 1).DesignedCapacity } catch {}; " +
                "try { $cycle=(Get-CimInstance -Namespace root/wmi -ClassName BatteryCycleCount | Select-Object -First 1).CycleCount } catch {}; " +
                "[pscustomobject]@{ Count=$b.Count; Charge= if ($b.Count -gt 0) { $b[0].EstimatedChargeRemaining } else { $null }; Design=$design; Full=$full; Cycle=$cycle } | ConvertTo-Json -Compress";
            var answer = SecurityPowerShell.RunAsync(script, CancellationToken.None).GetAwaiter().GetResult();
            if (!answer.Ran || answer.ExitCode != 0 || string.IsNullOrWhiteSpace(answer.Output))
                return new(false, null, null, null, null, answer.Error);
            using var doc = JsonDocument.Parse(answer.Output.Trim().TrimStart('\uFEFF'));
            var root = doc.RootElement;
            int count = Int(root, "Count") ?? 0;
            if (count <= 0) return new(false, null, null, null, null, null);
            return new(true, Int(root, "Design"), Int(root, "Full"), Int(root, "Charge"), Int(root, "Cycle"), null);
        }
        catch (Exception ex)
        {
            return new(false, null, null, null, null, ex.Message);
        }
    }

    internal static IReadOnlyList<HealthDiskSpaceReading> ReadDiskSpace()
    {
        var list = new List<HealthDiskSpaceReading>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.TotalSize <= 0) continue;
                    list.Add(new(drive.Name.TrimEnd('\\'), drive.TotalSize, drive.TotalFreeSpace));
                }
                catch { }
            }
        }
        catch { }
        return list;
    }

    internal static HealthSecurityFeatureReading ReadSecurityFeatures()
    {
        var device = DeviceSecurityCheckProvider.Read(new MachineRegistry(), Windows11Eligibility.ReadFacts);
        return new(
            device.SecureBoot is 1 ? true : device.SecureBoot is 0 ? false : null,
            device.SecureBootReadable,
            device.TpmVersion,
            device.TpmVersion is > 0 ? "Present" : device.TpmVersion is 0 ? "Not present" : "Unknown",
            ReadBitLocker(),
            ReadSmartScreen(),
            ReadDword(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA") is int lua ? lua != 0 : null,
            ReadHvci(),
            ReadDword(@"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity") is int vbs ? vbs != 0 : null,
            ReadCredentialGuard(),
            ServiceState("wuauserv"),
            ServiceState("wscsvc"),
            ReadPendingReboot(),
            ReadInsider());
    }

    internal static HealthPendingRebootReading ReadPendingReboot()
    {
        return new(
            KeyExists(WindowsServicingCheckProvider.WindowsUpdateRestartKey),
            KeyExists(WindowsServicingCheckProvider.ServicingRestartKey),
            ValueExists(WindowsServicingCheckProvider.SessionManagerKey, WindowsServicingCheckProvider.FileOperationsValue));
    }

    internal static HealthNetworkSnapshot ReadNetwork(string localIp, string? wanIp, string? isp)
    {
        string adapter = "", type = "", speed = "", wifi = "", signal = "", gateway = "", dns = "";
        bool? ipv4 = null, ipv6 = null, vpn = null;
        try
        {
            vpn = NetworkInterface.GetAllNetworkInterfaces().Any(n =>
                n.OperationalStatus == OperationalStatus.Up
                && n.NetworkInterfaceType is NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel);

            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback) continue;
                var props = nic.GetIPProperties();
                bool hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                if (!hasGateway && adapter.Length > 0) continue;

                adapter = nic.Name;
                type = nic.NetworkInterfaceType.ToString();
                speed = nic.Speed > 0 ? FormatLink(nic.Speed) : "";
                gateway = props.GatewayAddresses.Select(g => g.Address.ToString()).FirstOrDefault(s => s.Length > 0) ?? "";
                dns = string.Join(", ", props.DnsAddresses.Select(a => a.ToString()));
                ipv4 = props.UnicastAddresses.Any(u => u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                ipv6 = props.UnicastAddresses.Any(u => u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
                    && !u.Address.IsIPv6LinkLocal);
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                    ReadWifi(ref wifi, ref signal);
                if (hasGateway) break;
            }
        }
        catch
        {
            // Leave fields empty; the report shows Not available.
        }

        return new(
            Blank(type), Blank(adapter), Blank(speed), Blank(wifi), Blank(signal),
            Blank(gateway), Blank(dns), Blank(localIp), wanIp, isp,
            ipv4, ipv6, vpn, null, "");
    }

    internal static double? MeasureDnsResponseMs()
    {
        try
        {
            var sw = Stopwatch.StartNew();
            _ = System.Net.Dns.GetHostEntry("www.microsoft.com");
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Decodes the Security Center productState used by registered antivirus products.
    /// The middle byte 0x10/0x11 means on; the low byte 0x00 means signatures current.
    /// Unknown encodings stay unverified.
    /// </summary>
    internal static (bool? Enabled, bool? SignaturesCurrent) DecodeProductState(long? state)
    {
        if (state is not long value || value < 0) return (null, null);
        int enabledByte = (int)((value >> 8) & 0xFF);
        int signatureByte = (int)(value & 0xFF);
        bool? enabled = enabledByte is 0x10 or 0x11 ? true : enabledByte is 0x00 or 0x01 ? false : null;
        bool? current = signatureByte == 0x00 ? true : signatureByte is 0x10 or 0x01 ? false : null;
        return (enabled, current);
    }

    private static string ReadBitLocker()
    {
        try
        {
            const string script =
                SecurityPowerShell.Utf8Output +
                "try { $v=Get-CimInstance -Namespace root/cimv2/Security/MicrosoftVolumeEncryption -ClassName Win32_EncryptableVolume | Where-Object { $_.DriveLetter -eq $env:SystemDrive }; " +
                "if ($v) { [pscustomobject]@{ Status=[int]$v.ProtectionStatus; Conversion=[int]$v.ConversionStatus } | ConvertTo-Json -Compress } else { '{}' } } catch { [pscustomobject]@{ Error=[string]$_.Exception.Message } | ConvertTo-Json -Compress }";
            var answer = SecurityPowerShell.RunAsync(script, CancellationToken.None).GetAwaiter().GetResult();
            if (!answer.Ran || string.IsNullOrWhiteSpace(answer.Output)) return "Not available";
            using var doc = JsonDocument.Parse(answer.Output.Trim().TrimStart('\uFEFF'));
            if (doc.RootElement.TryGetProperty("Error", out _)) return "Not available";
            int? protection = Int(doc.RootElement, "Status");
            return protection switch
            {
                1 => "On",
                0 => "Off",
                _ => "Not available"
            };
        }
        catch
        {
            return "Not available";
        }
    }

    private static bool? ReadSmartScreen()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer");
            string? value = key?.GetValue("SmartScreenEnabled")?.ToString();
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (value.Equals("Off", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
        catch { return null; }
    }

    private static bool? ReadHvci()
    {
        int? enabled = ReadDword(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
        return enabled is int value ? value != 0 : null;
    }

    private static bool? ReadCredentialGuard()
    {
        int? enabled = ReadDword(@"SYSTEM\CurrentControlSet\Control\DeviceGuard", "LsaCfgFlags");
        return enabled is int value ? value != 0 : null;
    }

    private static string ReadInsider()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsSelfHost\Applicability");
            string? branch = key?.GetValue("BranchName")?.ToString();
            if (!string.IsNullOrWhiteSpace(branch)) return branch!;
            using var preview = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsSelfHost\UI\Strings");
            return preview is null ? "None reported" : "Preview configuration present";
        }
        catch { return "Not available"; }
    }

    private static string ServiceState(string name)
    {
        try
        {
            using var service = new ServiceController(name);
            return service.Status.ToString();
        }
        catch
        {
            return "Not available";
        }
    }

    private static void ReadWifi(ref string standard, ref string signal)
    {
        try
        {
            var start = new ProcessStartInfo("netsh", "wlan show interfaces")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            using var process = Process.Start(start);
            if (process is null) return;
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(4000);
            foreach (var line in output.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("Radio type", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("Radiotype", StringComparison.OrdinalIgnoreCase))
                    standard = AfterColon(trimmed);
                if (trimmed.StartsWith("Signal", StringComparison.OrdinalIgnoreCase))
                    signal = AfterColon(trimmed);
            }
        }
        catch { }
    }

    private static int? ReadDword(string key, string name)
    {
        try
        {
            using var hive = Registry.LocalMachine.OpenSubKey(key);
            return hive?.GetValue(name) is int value ? value : hive?.GetValue(name) is { } other && int.TryParse(other.ToString(), out int parsed) ? parsed : null;
        }
        catch { return null; }
    }

    private static bool? KeyExists(string path)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key is not null;
        }
        catch { return null; }
    }

    private static bool? ValueExists(string path, string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue(name) is not null;
        }
        catch { return null; }
    }

    private static int? Int(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) ? n : null;

    private static string AfterColon(string line)
    {
        int i = line.IndexOf(':');
        return i >= 0 ? line[(i + 1)..].Trim() : line;
    }

    private static string FormatLink(long bitsPerSecond)
    {
        if (bitsPerSecond >= 1_000_000_000) return (bitsPerSecond / 1_000_000_000d).ToString("0.#") + " Gbps";
        if (bitsPerSecond >= 1_000_000) return (bitsPerSecond / 1_000_000d).ToString("0.#") + " Mbps";
        return bitsPerSecond + " bps";
    }

    private static string Blank(string? value) => string.IsNullOrWhiteSpace(value) ? "" : value.Trim();
}
