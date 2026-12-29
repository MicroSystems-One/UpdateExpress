using System.IO;
using System.Text.Json;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using Xunit;

namespace UpdateExpress.Tests;

public class MachineIdentitySerialFallbackTests
{
    private const string VmUuid = "2194c1c4-4233-4a3c-9bf5-c6aea805e08b";

    [Fact]
    public void Real_serial_is_kept()
    {
        Assert.Equal("PF3LSREL", MachineIdentityReader.ChooseSerial("PF3LSREL", VmUuid, isVirtual: true));
        Assert.Equal("PF3LSREL", MachineIdentityReader.ChooseSerial("PF3LSREL", VmUuid, isVirtual: false));
        Assert.Equal("SN-TEST-001", MachineIdentityReader.ChooseSerial("  SN-TEST-001  ", VmUuid, isVirtual: true));
    }

    [Fact]
    public void Physical_pc_with_no_serial_stays_empty()
    {
        Assert.Equal("", MachineIdentityReader.ChooseSerial("", VmUuid, isVirtual: false));
        Assert.Equal("", MachineIdentityReader.ChooseSerial("—", VmUuid, isVirtual: false));
        Assert.Equal("", MachineIdentityReader.ChooseSerial("To Be Filled By O.E.M.", VmUuid, isVirtual: false));
        Assert.Equal("", MachineIdentityReader.ChooseSerial("Default string", VmUuid, isVirtual: false));
        Assert.Equal("", MachineIdentityReader.ChooseSerial("0", VmUuid, isVirtual: false));
        Assert.Equal(false, VirtualMachineDetectionService.Classify("LENOVO ThinkPad E14 Gen 3").IsVirtual);
        Assert.Equal(false, VirtualMachineDetectionService.Classify("Dell Inc. OptiPlex 7090").IsVirtual);
    }

    [Fact]
    public void Virtual_machine_with_no_serial_gets_the_stable_fallback()
    {
        Assert.Equal(true, VirtualMachineDetectionService.Classify("QEMU Standard PC (Q35 + ICH9, 2009)").IsVirtual);
        Assert.Equal(true, VirtualMachineDetectionService.Classify("innotek GmbH VirtualBox").IsVirtual);
        Assert.True(MachineIdentityReader.DetectedVirtualMachine("QEMU", "Standard PC (Q35 + ICH9, 2009)"));

        string first = MachineIdentityReader.ChooseSerial("", "2194C1C4-4233-4A3C-9BF5-C6AEA805E08B", isVirtual: true);
        string again = MachineIdentityReader.ChooseSerial("Default string", "{" + VmUuid + "}", isVirtual: true);
        string placeholder = MachineIdentityReader.ChooseSerial("0", VmUuid, isVirtual: true);

        Assert.Equal(VmUuid, first);
        Assert.Equal(first, again);
        Assert.Equal(first, placeholder);
        Assert.Equal(VmUuid, MachineIdentityReader.StableVmUuid(VmUuid));
        Assert.Equal("", MachineIdentityReader.ChooseSerial("", "00000000-0000-0000-0000-000000000000", isVirtual: true));
        Assert.Equal("", MachineIdentityReader.ChooseSerial("", "FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF", isVirtual: true));
        Assert.Equal("", MachineIdentityReader.ChooseSerial("", "", isVirtual: true));
        Assert.NotEqual("WINDOWS11-VM-01", first);
    }

    [Fact]
    public void Overview_and_both_qr_payloads_carry_the_vm_fallback_serial()
    {
        string serial = MachineIdentityReader.ChooseSerial("", VmUuid, isVirtual: true);
        var identity = new MachineIdentityReader.Identity("QEMU", "Standard PC", "—", serial, "WINDOWS11-VM-01");

        string identityPayload = IdentityQrPayload.Build(IdentityQrPayload.FromLive(
            identity, "10.0.0.2", "Windows 11 Pro 26H2"));
        using (var doc = JsonDocument.Parse(identityPayload[IdentityQrPayload.Prefix.Length..]))
        {
            var root = doc.RootElement;
            Assert.Equal(VmUuid, root.GetProperty("serialNumber").GetString());
            Assert.Equal("WINDOWS11-VM-01", root.GetProperty("deviceName").GetString());
            Assert.NotEqual(root.GetProperty("deviceName").GetString(), root.GetProperty("serialNumber").GetString());
        }

        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with { DeviceName = "WINDOWS11-VM-01" },
            Machine = identity,
            VirtualMachine = VirtualMachineDetectionService.Classify("QEMU Standard PC")
        });
        Assert.Equal(VmUuid, report.Assessment!.Identity.SerialNumber);
        string healthPayload = HealthQrPayload.Build(report.Assessment, includeIdentifyingInformation: true);
        using (var doc = JsonDocument.Parse(healthPayload[HealthQrPayload.Prefix.Length..]))
            Assert.Equal(VmUuid, doc.RootElement.GetProperty("serialNumber").GetString());

        string physicalEmpty = IdentityQrPayload.Build(IdentityQrPayload.FromLive(
            new MachineIdentityReader.Identity("Lenovo", "ThinkPad", "21HM", "—", "OFFICE-PC"),
            "10.0.0.2",
            "Windows 11 Pro 26H2"));
        Assert.DoesNotContain("serialNumber", physicalEmpty);
    }

    [Fact]
    public void Identity_read_uses_smbios_uuid_only_as_a_virtual_machine_fallback()
    {
        string reader = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "MachineIdentityReader.cs"));
        Assert.Contains("Uuid = [string]$prod.UUID", reader);
        Assert.Contains("ChooseSerial(", reader);
        Assert.Contains("DetectedVirtualMachine(", reader);
        Assert.Contains("ReadForHealthCheck() => Read()", reader);
        Assert.DoesNotContain("Guid.NewGuid", reader);
        Assert.Contains("ReadFast leaves the serial empty", reader);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }

    private static HealthStatusInputs HealthyInputs() =>
        new(
            DeviceName: "PC",
            LocalIp: "10.0.0.2",
            WanIp: "203.0.113.1",
            Defender: new DefenderState("green", "Updated", "ok", DateTime.Now, DateTime.Now, "1.2.3"),
            FirewallProfiles: new Dictionary<string, bool?> { ["Domain"] = true, ["Private"] = true, ["Public"] = true },
            PendingUpdates: Array.Empty<UpdateEntry>(),
            ApplicationUpdateCount: 0,
            Drives: new[]
            {
                new DriveHealthInfo { DiskNumber = 0, Model = "Disk0", Level = DriveHealthLevel.Good, HealthStatus = "Healthy", SmartStatusAvailable = true }
            },
            InternetOk: true,
            InternetDetail: "ok",
            OsSupport: new WindowsSupportReader.Result("Windows 11", "24H2", "supported", "ok"),
            Windows11: null,
            WindowsInventoryKnown: true,
            ApplicationInventoryKnown: true,
            InternetTestResult: null,
            InternetEmployeeCount: 1,
            IncludeInternetTest: false);
}
