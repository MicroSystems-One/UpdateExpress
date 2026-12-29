using System.IO;
using System.Text.Json;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using Xunit;

namespace UpdateExpress.Tests;

public class IdentityQrPayloadTests
{
    [Fact]
    public void Payload_uses_ueid1_and_the_equipment_keys_only()
    {
        string payload = IdentityQrPayload.Build(new IdentityQrPayload.Fields(
            "WIN11PRO-01",
            "2194c1c4-4233-4a3c-9bf5-c6aea805e08b",
            "innotek GmbH",
            "VirtualBox",
            "VirtualBox",
            "10.0.2.15",
            "Windows 11 Pro 26H2"));

        Assert.StartsWith("UEID1:", payload);
        Assert.StartsWith(IdentityQrPayload.Prefix, payload);
        Assert.DoesNotContain("UEHR1:", payload);
        string json = payload[IdentityQrPayload.Prefix.Length..];
        Assert.DoesNotContain("\r", json);
        Assert.DoesNotContain("\n", json);
        Assert.DoesNotContain(": ", json);
        Assert.DoesNotContain(", ", json);
        Assert.DoesNotContain("{ ", json);
        Assert.DoesNotContain(" }", json);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("WIN11PRO-01", root.GetProperty("deviceName").GetString());
        Assert.Equal("2194c1c4-4233-4a3c-9bf5-c6aea805e08b", root.GetProperty("serialNumber").GetString());
        Assert.Equal("innotek GmbH", root.GetProperty("manufacturer").GetString());
        Assert.Equal("VirtualBox", root.GetProperty("productNumber").GetString());
        Assert.Equal("VirtualBox", root.GetProperty("model").GetString());
        Assert.Equal("10.0.2.15", root.GetProperty("ipAddress").GetString());
        Assert.Equal("Windows 11 Pro 26H2", root.GetProperty("operatingSystem").GetString());
        Assert.False(root.GetProperty("windowsServer").GetBoolean());

        foreach (string forbidden in new[]
        {
            "v", "reportId", "generatedAt", "appVersion", "systemHealthScore", "coveragePercent",
            "completedCount", "relevantCount", "overallStatus", "categories", "checks", "internet",
            "biosVersion", "raidFound"
        })
            Assert.False(root.TryGetProperty(forbidden, out _), forbidden);

        var names = root.EnumerateObject().Select(p => p.Name).ToArray();
        Assert.Equal(
            new[] { "deviceName", "serialNumber", "manufacturer", "productNumber", "model", "ipAddress", "operatingSystem", "windowsServer" },
            names);
    }

    [Fact]
    public void Payload_marks_windows_server_and_omits_empty_values()
    {
        string payload = IdentityQrPayload.Build(new IdentityQrPayload.Fields(
            "SRV-01",
            "SN-SERVER-1",
            "Dell Inc.",
            "—",
            "",
            "192.168.1.20",
            "Windows Server 2022 Standard"));
        using var doc = JsonDocument.Parse(payload[IdentityQrPayload.Prefix.Length..]);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("windowsServer").GetBoolean());
        Assert.False(root.TryGetProperty("productNumber", out _));
        Assert.False(root.TryGetProperty("model", out _));
        Assert.Equal("192.168.1.20", root.GetProperty("ipAddress").GetString());
    }

    [Fact]
    public void Payload_omits_empty_and_placeholder_serials_and_does_not_use_the_device_name()
    {
        Assert.Null(IdentityQrPayload.RealSerial("—", "OFFICE-PC"));
        Assert.Null(IdentityQrPayload.RealSerial("  ", "OFFICE-PC"));
        Assert.Null(IdentityQrPayload.RealSerial("To Be Filled By O.E.M.", "OFFICE-PC"));
        Assert.Null(IdentityQrPayload.RealSerial("Default string", "OFFICE-PC"));
        Assert.Null(IdentityQrPayload.RealSerial("System Serial Number", "OFFICE-PC"));
        Assert.Null(IdentityQrPayload.RealSerial("00000000", "OFFICE-PC"));
        Assert.Null(IdentityQrPayload.RealSerial("OFFICE-PC", "OFFICE-PC"));
        Assert.Equal("PF3ABC12", IdentityQrPayload.RealSerial("PF3ABC12", "OFFICE-PC"));

        string empty = IdentityQrPayload.Build(IdentityQrPayload.FromLive(
            new MachineIdentityReader.Identity("Lenovo", "ThinkPad", "21HM", "—", "OFFICE-PC"),
            "10.0.0.2",
            "Windows 11 Pro 26H2"));
        Assert.DoesNotContain("serialNumber", empty);
        Assert.DoesNotContain("\"serialNumber\":\"OFFICE-PC\"", empty);
        Assert.Contains("\"deviceName\":\"OFFICE-PC\"", empty);

        var fast = new MachineIdentityReader.Identity("Lenovo", "ThinkPad", "21HM", "—", "OFFICE-PC");
        Assert.Equal("—", fast.Serial);
        string fromFast = IdentityQrPayload.Build(IdentityQrPayload.FromLive(fast, "10.0.0.2", "Windows 11"));
        Assert.DoesNotContain("serialNumber", fromFast);
    }

    [Fact]
    public void Front_page_qr_waits_for_the_cim_identity_read()
    {
        string root = RepoRoot();
        string window = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string qr = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.IdentityQr.cs"));
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        Assert.Contains("ShowMachineIdentity(MachineIdentityReader.ReadFast())", window);
        Assert.Contains("await Task.Run(MachineIdentityReader.Read)", window);
        Assert.Contains("_cimIdentityReady = true", window);
        Assert.Contains("RefreshIdentityQr()", window);
        Assert.DoesNotContain("IdentityQrPayload.Build", window);

        Assert.Contains("_cimIdentityReady && _shellPage == \"updates\"", qr);
        Assert.Contains("IdentityQrPayload.Build", qr);
        Assert.Contains("IdentityQrPayload.FromLive", qr);
        Assert.Contains("LocalNetworkReader.Read()", qr);
        Assert.Contains("WindowsSupportReader.Read()", qr);
        Assert.DoesNotContain("HealthQrPayload", qr);
        Assert.DoesNotContain("HealthAssessment", qr);
        Assert.DoesNotContain("MachineIdentityReader.ReadFast", qr);
        Assert.DoesNotContain("ReadFast()", qr);

        Assert.Contains("x:Name=\"IdentityQrHost\"", xaml);
        Assert.Contains("x:Name=\"IdentityQrImage\"", xaml);
        Assert.Contains("Visibility=\"Collapsed\"", xaml[xaml.IndexOf("x:Name=\"IdentityQrHost\"", StringComparison.Ordinal)..]);
        Assert.Contains("RefreshIdentityQr()", shell);
        Assert.Contains("_shellPage == \"updates\"", qr);

        Assert.Equal("QR-kode for PC-identitet", UiStrings.Norwegian["PC identity QR"]);
        Assert.Equal("PC identity QR", AppLanguage.ForLanguage("PC identity QR", "en"));
    }

    [Fact]
    public void Docs_list_the_identity_qr_prefix_and_keys()
    {
        string docs = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "identity-qr.md"));
        Assert.Contains("`UEID1:`", docs);
        Assert.Contains("UEHR1:", docs);
        foreach (string key in new[]
        {
            "deviceName", "serialNumber", "manufacturer", "productNumber", "model",
            "ipAddress", "operatingSystem", "windowsServer"
        })
            Assert.Contains("`" + key + "`", docs);
        Assert.DoesNotContain("systemHealthScore", docs);
        Assert.Contains("does not need a health check", docs);
        Assert.Contains("ReadFast", docs);
    }

    [Fact]
    public void Identity_qr_encodes_without_a_health_snapshot()
    {
        string payload = IdentityQrPayload.Build(new IdentityQrPayload.Fields(
            "WIN11PRO-01", "SN-1", "Lenovo", "21HM", "ThinkPad", "10.0.2.15", "Windows 11 Pro 26H2"));
        var modules = HealthQrCode.Modules(payload);
        Assert.True(modules.GetLength(0) >= 21 + HealthQrCode.QuietZone * 2);
        Assert.False(modules[0, 0]);
        Assert.True(modules[HealthQrCode.QuietZone, HealthQrCode.QuietZone]);
        Assert.DoesNotContain("systemHealthScore", payload);
        Assert.DoesNotContain("checks", payload);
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
}
