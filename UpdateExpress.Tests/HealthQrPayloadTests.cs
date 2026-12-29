using System.IO;
using System.Text;
using System.Text.Json;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using UpdateExpress.Services.Security.Providers;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthQrPayloadTests
{
    [Fact]
    public void Payload_includes_check_statuses_and_excludes_internet_history()
    {
        string historyPath = Path.Combine(Path.GetTempPath(), "ue-health-qr-history-" + Guid.NewGuid().ToString("N") + ".json");
        NetworkInternetHistoryStore.PathOverride = historyPath;
        try
        {
            File.WriteAllText(historyPath, """
                [
                  {
                    "At": "2026-12-20T10:00:00+01:00",
                    "DownloadMbps": 999.91,
                    "UploadMbps": 888.82,
                    "IdlePingMs": 77.7,
                    "SharedScore": 12
                  }
                ]
                """);

            var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()));
            var snapshot = report.Assessment!;
            string payload = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: true);

            Assert.StartsWith(HealthQrPayload.Prefix, payload);
            using var doc = JsonDocument.Parse(payload[HealthQrPayload.Prefix.Length..]);
            var root = doc.RootElement;
            Assert.Equal(1, root.GetProperty("v").GetInt32());
            Assert.Equal(snapshot.ReportId, root.GetProperty("reportId").GetString());
            Assert.Equal(snapshot.AppVersion, root.GetProperty("appVersion").GetString());
            Assert.Equal(snapshot.Identity.DeviceName, root.GetProperty("deviceName").GetString());
            Assert.False(root.TryGetProperty("serialNumber", out _));

            var checks = root.GetProperty("checks");
            Assert.Equal(snapshot.Checks.Count, checks.GetArrayLength());
            for (int i = 0; i < snapshot.Checks.Count; i++)
            {
                Assert.Equal(snapshot.Checks[i].Id, checks[i][0].GetString());
                Assert.Equal(snapshot.Checks[i].Status.ToString(), checks[i][1].GetString());
            }

            Assert.DoesNotContain("999.91", payload);
            Assert.DoesNotContain("888.82", payload);
            Assert.DoesNotContain("77.7", payload);
            Assert.DoesNotContain("history", payload, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Last 5", payload, StringComparison.OrdinalIgnoreCase);
            Assert.True(Encoding.UTF8.GetByteCount(payload) <= HealthQrPayload.ScannableByteLimit
                || !root.TryGetProperty("internet", out _));
        }
        finally
        {
            NetworkInternetHistoryStore.PathOverride = null;
            if (File.Exists(historyPath)) File.Delete(historyPath);
        }
    }

    [Fact]
    public void Payload_omits_device_name_when_identifying_information_is_off()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs() with { DeviceName = "SECRET-PC" });
        string named = HealthQrPayload.Build(report.Assessment!, includeIdentifyingInformation: true);
        string hidden = HealthQrPayload.Build(report.Assessment!, includeIdentifyingInformation: false);
        Assert.Contains("\"deviceName\":\"SECRET-PC\"", named);
        Assert.Contains("\"ipAddress\":\"10.0.0.2\"", named);
        Assert.DoesNotContain("SECRET-PC", hidden);
        Assert.DoesNotContain("deviceName", hidden);
        Assert.DoesNotContain("serialNumber", hidden);
        Assert.DoesNotContain("ipAddress", hidden);
        Assert.DoesNotContain("10.0.0.2", hidden);
        Assert.DoesNotContain("manufacturer", hidden);
        Assert.DoesNotContain("productNumber", hidden);
    }

    [Fact]
    public void Health_check_identity_keeps_firmware_serial_and_overview_model()
    {
        string health = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.HealthStatus.cs"));
        Assert.Contains("MachineIdentityReader.ReadForHealthCheck", health);
        Assert.DoesNotContain("MachineIdentityReader.ReadFast", health);

        var fast = MachineIdentityReader.ReadFast();
        Assert.Equal("—", fast.Serial);

        var overview = MachineIdentityReader.Read();
        var healthIdentity = MachineIdentityReader.ReadForHealthCheck();
        Assert.Equal(overview.Serial, healthIdentity.Serial);
        Assert.Equal(overview.Model, healthIdentity.Model);
        Assert.Equal(overview.Product, healthIdentity.Product);
        if (healthIdentity.Serial != "—")
            Assert.NotEqual(fast.Serial, healthIdentity.Serial);

        var lenovo = new MachineIdentityReader.Identity(
            "Lenovo", "ThinkPad E14 Gen 3", "20Y700AHMX", "PF3LSREL", "FOROUZAN");
        Assert.NotEqual(fast.Serial, lenovo.Serial);

        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with { DeviceName = "FOROUZAN", LocalIp = "192.168.1.16" },
            Machine = lenovo
        });
        var snapshot = report.Assessment!;
        Assert.Equal("PF3LSREL", snapshot.Identity.SerialNumber);
        Assert.Equal("ThinkPad E14 Gen 3", snapshot.Identity.Model);
        Assert.Equal("20Y700AHMX", snapshot.Identity.ProductNumber);
        Assert.Equal("FOROUZAN", snapshot.Identity.DeviceName);

        string payload = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: true);
        using var doc = JsonDocument.Parse(payload[HealthQrPayload.Prefix.Length..]);
        var root = doc.RootElement;
        Assert.Equal("PF3LSREL", root.GetProperty("serialNumber").GetString());
        Assert.Equal("ThinkPad E14 Gen 3", root.GetProperty("model").GetString());
        Assert.Equal("20Y700AHMX", root.GetProperty("productNumber").GetString());
        Assert.Equal("FOROUZAN", root.GetProperty("deviceName").GetString());
        Assert.NotEqual(root.GetProperty("deviceName").GetString(), root.GetProperty("serialNumber").GetString());

        var emptySerial = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with { DeviceName = "FOROUZAN" },
            Machine = lenovo with { Serial = fast.Serial }
        });
        Assert.Equal("—", emptySerial.Assessment!.Identity.SerialNumber);
        string emptyPayload = HealthQrPayload.Build(emptySerial.Assessment, includeIdentifyingInformation: true);
        Assert.DoesNotContain("serialNumber", emptyPayload);
        Assert.DoesNotContain("\"serialNumber\":\"FOROUZAN\"", emptyPayload);
    }

    [Fact]
    public void Payload_includes_serial_number_only_with_identifying_information()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with { DeviceName = "SECRET-PC" },
            Machine = new MachineIdentityReader.Identity("Lenovo", "ThinkPad", "123", "SN-TEST-001", "SECRET-PC")
        });
        var snapshot = report.Assessment!;
        Assert.Equal("SN-TEST-001", snapshot.Identity.SerialNumber);

        string named = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: true);
        using (var doc = JsonDocument.Parse(named[HealthQrPayload.Prefix.Length..]))
        {
            var root = doc.RootElement;
            Assert.Equal("SECRET-PC", root.GetProperty("deviceName").GetString());
            Assert.Equal("SN-TEST-001", root.GetProperty("serialNumber").GetString());
        }

        string hidden = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: false);
        Assert.DoesNotContain("SN-TEST-001", hidden);
        Assert.DoesNotContain("serialNumber", hidden);
        Assert.DoesNotContain("SECRET-PC", hidden);
        Assert.DoesNotContain("manufacturer", hidden);
        Assert.DoesNotContain("productNumber", hidden);
        Assert.DoesNotContain("ipAddress", hidden);
        Assert.DoesNotContain("Lenovo", hidden);

        var redacted = HealthReportPrivacy.Apply(snapshot, new HealthReportOptions { IncludeIdentifyingInformation = false });
        string anonymized = HealthQrPayload.Build(redacted, includeIdentifyingInformation: false);
        Assert.DoesNotContain("SN-TEST-001", anonymized);
        Assert.DoesNotContain("serialNumber", anonymized);
        Assert.DoesNotContain("deviceName", anonymized);
        Assert.DoesNotContain("manufacturer", anonymized);
        Assert.DoesNotContain("ipAddress", anonymized);
    }

    [Fact]
    public void Payload_omits_empty_serial_and_does_not_use_the_device_name()
    {
        var empty = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with { DeviceName = "WINDOWS11-VM-01" },
            Machine = new MachineIdentityReader.Identity("Qemu", "Standard PC", "—", "—", "WINDOWS11-VM-01")
        });
        Assert.Equal("—", empty.Assessment!.Identity.SerialNumber);
        string emptyPayload = HealthQrPayload.Build(empty.Assessment, includeIdentifyingInformation: true);
        using (var doc = JsonDocument.Parse(emptyPayload[HealthQrPayload.Prefix.Length..]))
        {
            var root = doc.RootElement;
            Assert.Equal("WINDOWS11-VM-01", root.GetProperty("deviceName").GetString());
            Assert.False(root.TryGetProperty("serialNumber", out _));
        }
        Assert.DoesNotContain("\"serialNumber\":\"WINDOWS11-VM-01\"", emptyPayload);

        var blank = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with { DeviceName = "OFFICE-PC" },
            Machine = new MachineIdentityReader.Identity("Lenovo", "ThinkPad", "123", "  ", "OFFICE-PC")
        });
        string blankPayload = HealthQrPayload.Build(blank.Assessment!, includeIdentifyingInformation: true);
        Assert.DoesNotContain("serialNumber", blankPayload);
        Assert.DoesNotContain("\"serialNumber\":\"OFFICE-PC\"", blankPayload);
    }

    [Fact]
    public void Payload_includes_identity_os_and_measured_values_when_the_report_has_them()
    {
        var yesterday = DateTime.Now.Date.AddDays(-1).AddHours(6);
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with
            {
                DeviceName = "OFFICE-PC",
                LocalIp = "192.168.10.20",
                OsSupport = new WindowsSupportReader.Result("Windows Server 2022 Standard", "21H2", "supported", "ok"),
                Defender = new DefenderState("green", "Updated", "ok", DateTime.Now, yesterday, "1.2.3"),
                Drives = new[]
                {
                    new DriveHealthInfo
                    {
                        DiskNumber = 0,
                        Model = "RAID Disk",
                        DriveLetters = "C:",
                        Level = DriveHealthLevel.Good,
                        HealthStatus = "Healthy",
                        SmartStatusAvailable = true,
                        SizeBytes = 1000,
                        BusType = "RAID",
                        MediaType = "SSD",
                        TemperatureC = 41
                    }
                }
            },
            Machine = new MachineIdentityReader.Identity("Lenovo", "ThinkPad T14", "21HM", "SN-QR-9", "OFFICE-PC"),
            CollectedExtended = true,
            VirtualMachine = new VirtualMachineInfo(false, "", "Lenovo", "physical"),
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 460) },
            Hardware = new PcHardwareReader.Snapshot
            {
                CpuUsagePercent = 17,
                MemoryInstalledBytes = 1000,
                MemoryUsedBytes = 390,
                ThermalZones = new[] { new PcHardwareReader.ThermalZone("CPU", 42) },
                GpuAdapters = new[] { new PcHardwareReader.GpuAdapter("GPU", 51) },
                Firmware = new[]
                {
                    new PcHardwareReader.FirmwareItem("bios", "Lenovo", "N3MET32W", "2024-01-01"),
                    new PcHardwareReader.FirmwareItem("disk", "RAID Disk", "1.0", "RAID · SSD")
                },
                Drives = new[] { new PcHardwareReader.DriveUse("C:", 1000, 540) }
            }
        });
        var snapshot = report.Assessment!;
        string payload = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: true);
        using var doc = JsonDocument.Parse(payload[HealthQrPayload.Prefix.Length..]);
        var root = doc.RootElement;

        Assert.Equal("OFFICE-PC", root.GetProperty("deviceName").GetString());
        Assert.Equal("SN-QR-9", root.GetProperty("serialNumber").GetString());
        Assert.Equal("Lenovo", root.GetProperty("manufacturer").GetString());
        Assert.Equal("21HM", root.GetProperty("productNumber").GetString());
        Assert.Equal("ThinkPad T14", root.GetProperty("model").GetString());
        Assert.Equal("192.168.10.20", root.GetProperty("ipAddress").GetString());
        Assert.Equal("Windows Server 2022 Standard", root.GetProperty("operatingSystem").GetString());
        Assert.True(root.GetProperty("windowsServer").GetBoolean());
        Assert.Equal("N3MET32W", root.GetProperty("biosVersion").GetString());
        Assert.True(root.GetProperty("raidFound").GetBoolean());
        Assert.Equal(42, root.GetProperty("cpuTempC").GetDouble());
        Assert.Equal(51, root.GetProperty("gpuTempC").GetDouble());
        Assert.Equal(41, root.GetProperty("diskTempC").GetDouble());
        Assert.Equal(17, root.GetProperty("cpuUsagePercent").GetDouble());
        Assert.Equal(39, root.GetProperty("memoryUsagePercent").GetDouble());
        Assert.Equal(54, root.GetProperty("diskUsagePercent").GetDouble());
        Assert.Equal(46, root.GetProperty("diskFreePercent").GetDouble());
        Assert.Equal("Up to date", root.GetProperty("windowsUpdateResult").GetString());
        Assert.Equal("Up to date", root.GetProperty("driverFirmwareResult").GetString());
        Assert.Equal("Microsoft Defender Antivirus", root.GetProperty("antivirusProduct").GetString());
        Assert.False(root.GetProperty("antivirusUpdatedToday").GetBoolean());
        Assert.Equal(yesterday.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), root.GetProperty("antivirusUpdatedAt").GetString());
        Assert.Equal("On", root.GetProperty("firewallStatus").GetString());
        Assert.Equal(2, root.GetProperty("checks")[0].GetArrayLength());
        Assert.True(Encoding.UTF8.GetByteCount(payload) <= HealthQrPayload.ScannableByteLimit);

        string hidden = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: false);
        Assert.DoesNotContain("OFFICE-PC", hidden);
        Assert.DoesNotContain("SN-QR-9", hidden);
        Assert.DoesNotContain("Lenovo", hidden);
        Assert.DoesNotContain("21HM", hidden);
        Assert.DoesNotContain("ThinkPad T14", hidden);
        Assert.DoesNotContain("192.168.10.20", hidden);
        Assert.Contains("\"operatingSystem\":\"Windows Server 2022 Standard\"", hidden);
        Assert.Contains("\"windowsServer\":true", hidden);
        Assert.Contains("\"biosVersion\":\"N3MET32W\"", hidden);
        Assert.Contains("\"firewallStatus\":\"On\"", hidden);
        Assert.DoesNotContain("wanIp", hidden, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("203.0.113.1", hidden);
    }

    [Fact]
    public void Payload_disk_percents_use_the_system_volume_when_the_physical_disk_is_larger()
    {
        const long physicalBytes = 1_000_000_000_000;
        const long volumeBytes = 200_000_000_000;
        const long freeBytes = 100_000_000_000;
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with
            {
                Drives = new[]
                {
                    new DriveHealthInfo
                    {
                        DiskNumber = 0,
                        Model = "Disk0",
                        DriveLetters = "C:",
                        Level = DriveHealthLevel.Good,
                        HealthStatus = "Healthy",
                        SmartStatusAvailable = true,
                        SizeBytes = physicalBytes
                    }
                }
            },
            CollectedExtended = true,
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", volumeBytes, freeBytes) },
            Hardware = new PcHardwareReader.Snapshot
            {
                Drives = new[] { new PcHardwareReader.DriveUse("C:", volumeBytes, volumeBytes - freeBytes) }
            }
        });
        var snapshot = report.Assessment!;
        var system = snapshot.Hardware!.Storage.Single(d => d.IsSystemDisk);
        Assert.Equal(physicalBytes, system.TotalBytes);
        Assert.Equal(freeBytes, system.FreeBytes);

        string payload = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: true);
        using var doc = JsonDocument.Parse(payload[HealthQrPayload.Prefix.Length..]);
        var root = doc.RootElement;
        Assert.Equal(50, root.GetProperty("diskUsagePercent").GetDouble());
        Assert.Equal(50, root.GetProperty("diskFreePercent").GetDouble());
        Assert.NotEqual(90, root.GetProperty("diskUsagePercent").GetDouble());
        Assert.NotEqual(10, root.GetProperty("diskFreePercent").GetDouble());
    }

    [Fact]
    public void Payload_marks_a_windows_client_and_omits_empty_optional_values()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs() with { DeviceName = "CLIENT-PC" });
        string payload = HealthQrPayload.Build(report.Assessment!, includeIdentifyingInformation: true);
        using var doc = JsonDocument.Parse(payload[HealthQrPayload.Prefix.Length..]);
        var root = doc.RootElement;
        Assert.Equal("Windows 11", root.GetProperty("operatingSystem").GetString());
        Assert.False(root.GetProperty("windowsServer").GetBoolean());
        Assert.Equal("On", root.GetProperty("firewallStatus").GetString());
        Assert.Equal("Up to date", root.GetProperty("windowsUpdateResult").GetString());
        Assert.False(root.TryGetProperty("cpuTempC", out _));
        Assert.False(root.TryGetProperty("biosVersion", out _));
        Assert.False(root.TryGetProperty("antivirusUpdatedAt", out _));
        Assert.DoesNotContain("\"manufacturer\":\"\"", payload);
        Assert.DoesNotContain("history", payload, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Docs_list_the_new_qr_keys()
    {
        string docs = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "health-qr.md"));
        foreach (string key in new[]
        {
            "manufacturer", "productNumber", "model", "ipAddress", "operatingSystem", "windowsServer",
            "biosVersion", "raidFound", "cpuTempC", "gpuTempC", "diskTempC", "cpuUsagePercent",
            "memoryUsagePercent", "diskUsagePercent", "diskFreePercent", "windowsUpdateResult",
            "driverFirmwareResult", "antivirusProduct", "antivirusUpdatedToday", "antivirusUpdatedAt",
            "firewallStatus"
        })
            Assert.Contains("`" + key + "`", docs);
        Assert.DoesNotContain("Network addresses are never placed in the QR", docs);
        Assert.Contains("`ipAddress`", docs);
    }

    [Fact]
    public void Payload_includes_latest_internet_measurements_when_they_fit()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(includeInternet: true, internet: FastInternet()) with { DeviceName = "WINDOWS11-VM-01" },
            Machine = new MachineIdentityReader.Identity("Lenovo", "ThinkPad", "123", "PF3ABC12", "WINDOWS11-VM-01")
        });
        var snapshot = report.Assessment!;
        Assert.NotNull(snapshot.Internet);
        string withInternet = HealthQrPayload.Serialize(snapshot, true, includeInternet: true);
        string withoutInternet = HealthQrPayload.Serialize(snapshot, true, includeInternet: false);
        string built = HealthQrPayload.Build(snapshot, true);

        Assert.True(Encoding.UTF8.GetByteCount(withInternet) <= HealthQrPayload.ScannableByteLimit,
            "Typical internet payload is " + Encoding.UTF8.GetByteCount(withInternet) + " bytes.");
        Assert.Equal(withInternet, built);
        using var doc = JsonDocument.Parse(withInternet[HealthQrPayload.Prefix.Length..]);
        var internet = doc.RootElement.GetProperty("internet");
        Assert.Equal("PF3ABC12", doc.RootElement.GetProperty("serialNumber").GetString());
        Assert.True(doc.RootElement.TryGetProperty("systemHealthScore", out _));
        Assert.True(doc.RootElement.TryGetProperty("overallStatus", out _));
        Assert.True(doc.RootElement.TryGetProperty("checks", out _));
        Assert.Equal(snapshot.Internet!.Assessment.Score, internet.GetProperty("score").GetInt32());
        Assert.Equal(snapshot.Internet.Assessment.DownloadMbps, internet.GetProperty("downloadMbps").GetDouble());
        Assert.Equal(snapshot.Internet.Assessment.UploadMbps, internet.GetProperty("uploadMbps").GetDouble());
        Assert.True(Encoding.UTF8.GetByteCount(withoutInternet) < Encoding.UTF8.GetByteCount(withInternet));
    }

    [Fact]
    public void Finished_report_shows_the_qr_and_the_pdf_does_not()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        int section = xaml.IndexOf("x:Name=\"HealthStatusSection\"", StringComparison.Ordinal);
        int toggle = xaml.IndexOf("x:Name=\"HealthStatusQrToggleButton\"", StringComparison.Ordinal);
        int refresh = xaml.IndexOf("x:Name=\"HealthStatusRefreshButton\"", StringComparison.Ordinal);
        int pdfButton = xaml.IndexOf("x:Name=\"HealthStatusPdfButton\"", StringComparison.Ordinal);
        int printButton = xaml.IndexOf("x:Name=\"HealthStatusPrintButton\"", StringComparison.Ordinal);
        int body = xaml.IndexOf("x:Name=\"HealthStatusReportBody\"", StringComparison.Ordinal);
        int qr = xaml.IndexOf("x:Name=\"HealthStatusQrImage\"", StringComparison.Ordinal);
        int heading = xaml.IndexOf("x:Name=\"HealthStatusReportHeading\"", StringComparison.Ordinal);
        Assert.True(section >= 0 && toggle > section && toggle < refresh);
        Assert.True(refresh < pdfButton && pdfButton < printButton && printButton < body);
        Assert.True(body < qr && qr < heading);

        string ui = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.HealthStatus.cs"));
        Assert.Contains("HealthQrPayload.Build", ui);
        Assert.Contains("includeIdentifyingInformation: true", ui);
        Assert.Contains("ChoosePixelsPerModule", ui);
        Assert.Contains("OnScreenMaxDip", ui);
        Assert.Equal(2, HealthQrCode.PreferredPixelsPerModule);
        Assert.Equal(4, HealthQrCode.QuietZone);
        Assert.DoesNotContain("Width=\"132\"", xaml);
        Assert.DoesNotContain("HealthStatusQrImage\" Width=\"132\"", xaml);

        string pdf = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "HealthStatusPdfReport.cs"));
        Assert.DoesNotContain("DrawHealthQr(", pdf);
        Assert.DoesNotContain("HealthQrPayload.Build", pdf);
        Assert.DoesNotContain("IdentityQrPayload", pdf);
        Assert.DoesNotContain("UEHR1:", pdf);
        Assert.DoesNotContain("UEID1:", pdf);

        string docs = File.ReadAllText(Path.Combine(root, "docs", "health-qr.md"));
        Assert.Contains("The health PDF does not print a QR code.", docs);
        Assert.DoesNotContain("PDF QR stays visible on page 1", docs);
        Assert.DoesNotContain("The PDF QR stays 88 points on page 1", docs);

        Assert.Equal("QR-kode for helserapport", UiStrings.Norwegian["Health report QR"]);
        Assert.Equal("Health report QR", AppLanguage.ForLanguage("Health report QR", "en"));
        Assert.True(File.Exists(Path.Combine(root, "docs", "health-qr.md")));
    }

    [Fact]
    public void In_app_qr_starts_closed_and_the_same_button_toggles_it()
    {
        Assert.True(HealthQrView.ClosedByDefault);
        Assert.True(HealthQrView.Toggle(false));
        Assert.False(HealthQrView.Toggle(true));
        Assert.Equal(HealthQrView.ShowButtonKey, HealthQrView.ButtonKey(false));
        Assert.Equal(HealthQrView.HideButtonKey, HealthQrView.ButtonKey(true));

        Assert.Equal("Vis QR-kode", UiStrings.Norwegian[HealthQrView.ShowButtonKey]);
        Assert.Equal("Skjul QR-kode", UiStrings.Norwegian[HealthQrView.HideButtonKey]);
        Assert.Equal("Show QR code", AppLanguage.ForLanguage(HealthQrView.ShowButtonKey, "en"));
        Assert.Equal("Hide QR code", AppLanguage.ForLanguage(HealthQrView.HideButtonKey, "en"));
        Assert.Equal("Vis QR-kode", AppLanguage.ForLanguage(HealthQrView.ShowButtonKey, "no"));
        Assert.Equal("Skjul QR-kode", AppLanguage.ForLanguage(HealthQrView.HideButtonKey, "no"));

        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        Assert.Contains("x:Name=\"HealthStatusQrToggleButton\"", xaml);
        Assert.Contains("Content=\"Show QR code\"", xaml);
        Assert.Contains("Click=\"HealthStatusQrToggle_Click\"", xaml);
        Assert.Contains("x:Name=\"HealthStatusQrPanel\" Visibility=\"Collapsed\"", xaml);
        Assert.Contains("MouseLeftButtonUp=\"HealthStatusQr_Click\"", xaml);
        Assert.Contains("x:Name=\"ShellPageTitle\"", xaml);
        Assert.Contains("x:Name=\"ProductOverviewInfo\"", xaml);
        int body = xaml.IndexOf("x:Name=\"HealthStatusReportBody\"", StringComparison.Ordinal);
        int heading = xaml.IndexOf("x:Name=\"HealthStatusReportHeading\"", StringComparison.Ordinal);
        Assert.True(body >= 0 && heading > body);
        Assert.DoesNotContain("Health report QR</TextBlock>", xaml[body..heading]);
        int actionRow = xaml.IndexOf("<StackPanel DockPanel.Dock=\"Right\" Orientation=\"Horizontal\" VerticalAlignment=\"Center\">", StringComparison.Ordinal);
        int refresh = xaml.IndexOf("x:Name=\"HealthStatusRefreshButton\"", StringComparison.Ordinal);
        int toggle = xaml.IndexOf("x:Name=\"HealthStatusQrToggleButton\"", StringComparison.Ordinal);
        Assert.True(actionRow >= 0 && toggle > actionRow && toggle < refresh);
        Assert.True(toggle < body);

        string ui = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.HealthStatus.cs"));
        Assert.Contains("HealthQrView.ClosedByDefault", ui);
        Assert.Contains("HealthStatusQrToggle_Click", ui);
        Assert.Contains("HealthQrView.Toggle", ui);
        Assert.Contains("HealthStatusQr_Click", ui);
        Assert.Contains("ChoosePixelsPerModule", ui);

        string docs = File.ReadAllText(Path.Combine(root, "docs", "health-qr.md"));
        Assert.Contains("Vis QR-kode", docs);
        Assert.Contains("Show QR code", docs);
        Assert.Contains("Skjul QR-kode", docs);
        Assert.Contains("Hide QR code", docs);
        Assert.Contains("closed when the finished report opens", docs);
        Assert.Contains("immediately to the left of", docs);
        Assert.Contains("Oppdater status", docs);
        Assert.Contains("Refresh status", docs);
        Assert.Contains("preferably 2", docs);
        Assert.Contains("400 DIP", docs);
        Assert.Contains("quiet zone stays 4 modules", docs);
    }

    [Fact]
    public void Qr_toggle_sits_on_the_top_action_row_left_of_refresh_status()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        int section = xaml.IndexOf("x:Name=\"HealthStatusSection\"", StringComparison.Ordinal);
        int complete = xaml.IndexOf("x:Name=\"CompleteUpdateSection\"", StringComparison.Ordinal);
        Assert.True(section >= 0 && complete > section);
        string page = xaml[section..complete];

        int actionRow = page.IndexOf("<StackPanel DockPanel.Dock=\"Right\" Orientation=\"Horizontal\" VerticalAlignment=\"Center\">", StringComparison.Ordinal);
        int actionRowEnd = page.IndexOf("</StackPanel>", actionRow, StringComparison.Ordinal);
        Assert.True(actionRow >= 0 && actionRowEnd > actionRow);
        string buttons = page[actionRow..actionRowEnd];
        int toggle = buttons.IndexOf("x:Name=\"HealthStatusQrToggleButton\"", StringComparison.Ordinal);
        int refresh = buttons.IndexOf("x:Name=\"HealthStatusRefreshButton\"", StringComparison.Ordinal);
        int pdf = buttons.IndexOf("x:Name=\"HealthStatusPdfButton\"", StringComparison.Ordinal);
        int print = buttons.IndexOf("x:Name=\"HealthStatusPrintButton\"", StringComparison.Ordinal);
        Assert.True(toggle >= 0 && refresh > toggle && pdf > refresh && print > pdf);
        Assert.Contains("Visibility=\"Collapsed\"", buttons[toggle..refresh]);

        int body = page.IndexOf("x:Name=\"HealthStatusReportBody\"", StringComparison.Ordinal);
        int qrHost = page.IndexOf("x:Name=\"HealthStatusQrHost\"", StringComparison.Ordinal);
        int qr = page.IndexOf("x:Name=\"HealthStatusQrImage\"", StringComparison.Ordinal);
        int heading = page.IndexOf("x:Name=\"HealthStatusReportHeading\"", StringComparison.Ordinal);
        Assert.True(body >= 0 && qrHost > body && qr > qrHost && heading > qr);
        Assert.DoesNotContain("x:Name=\"HealthStatusQrToggleButton\"", page[body..]);

        string ui = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.HealthStatus.cs"));
        Assert.Contains("HealthStatusQrToggleButton.Visibility = hasQr && reportShown", ui);
        Assert.Contains("ApplyHealthQrVisibility()", ui);

        string reportDocs = File.ReadAllText(Path.Combine(root, "docs", "HealthReport-2.0.md"));
        Assert.Contains("immediately to the left of", reportDocs);
        Assert.Contains("Oppdater status", reportDocs);
    }

    [Fact]
    public void Qr_modules_encode_the_payload()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs());
        string payload = HealthQrPayload.Build(report.Assessment!, true);
        var modules = HealthQrCode.Modules(payload);
        Assert.True(modules.GetLength(0) >= 21 + HealthQrCode.QuietZone * 2);
        Assert.False(modules[0, 0]);
        Assert.True(modules[HealthQrCode.QuietZone, HealthQrCode.QuietZone]);
    }

    [Fact]
    public void Display_size_keeps_whole_physical_pixels_per_module()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()));
        string payload = HealthQrPayload.Build(report.Assessment!, true);
        int modules = HealthQrCode.Modules(payload).GetLength(0);
        Assert.True(modules > 132, "A finished health-report QR is wider than the old 132-pixel image.");

        foreach (double dpi in new[] { 1.0, 1.25, 1.5, 2.0 })
        {
            int ppm = HealthQrCode.ChoosePixelsPerModule(
                modules,
                dpi,
                HealthQrCode.OnScreenMaxDip,
                HealthQrCode.PreferredPixelsPerModule);
            Assert.True(ppm >= HealthQrCode.MinimumPixelsPerModule);
            int physical = HealthQrCode.DisplayPhysicalPixels(modules, ppm);
            Assert.Equal(modules * ppm, physical);
            Assert.True(physical >= modules);
            double dip = HealthQrCode.DisplayDip(modules, ppm, dpi);
            Assert.Equal(physical, (int)Math.Round(dip * dpi));
            Assert.True(dip <= HealthQrCode.OnScreenMaxDip || ppm == HealthQrCode.MinimumPixelsPerModule);
        }

        int onScreen = HealthQrCode.ChoosePixelsPerModule(
            modules,
            1.0,
            HealthQrCode.OnScreenMaxDip,
            HealthQrCode.PreferredPixelsPerModule);
        Assert.Equal(HealthQrCode.PreferredPixelsPerModule, onScreen);
        Assert.True(HealthQrCode.DisplayDip(modules, onScreen, 1.0) <= HealthQrCode.OnScreenMaxDip);
        Assert.True(
            HealthQrCode.DisplayPhysicalPixels(modules, onScreen)
            < HealthQrCode.DisplayPhysicalPixels(modules, 3),
            "The on-screen QR is smaller than the previous 3 pixels per module size.");

        int cramped = HealthQrCode.ChoosePixelsPerModule(modules, 1.0, maxDipWidth: 132);
        Assert.Equal(HealthQrCode.MinimumPixelsPerModule, cramped);
        Assert.Equal(modules, HealthQrCode.DisplayPhysicalPixels(modules, cramped));
    }

    [Fact]
    public void Smaller_on_screen_qr_keeps_the_same_payload_and_quiet_zone()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()) with
        {
            DeviceName = "WINDOWS11-VM-01"
        });
        var snapshot = report.Assessment!;
        string payload = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: true);
        string again = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: true);
        Assert.Equal(payload, again);
        Assert.StartsWith(HealthQrPayload.Prefix, payload);
        using var doc = JsonDocument.Parse(payload[HealthQrPayload.Prefix.Length..]);
        var root = doc.RootElement;
        Assert.Equal(HealthQrPayload.FormatVersion, root.GetProperty("v").GetInt32());
        Assert.Equal(snapshot.ReportId, root.GetProperty("reportId").GetString());
        Assert.Equal("WINDOWS11-VM-01", root.GetProperty("deviceName").GetString());
        Assert.True(root.TryGetProperty("systemHealthScore", out _));
        Assert.True(root.TryGetProperty("overallStatus", out _));
        Assert.Equal(snapshot.Checks.Count, root.GetProperty("checks").GetArrayLength());
        Assert.True(root.TryGetProperty("internet", out _));

        var modules = HealthQrCode.Modules(payload);
        int size = modules.GetLength(0);
        Assert.Equal(4, HealthQrCode.QuietZone);
        Assert.True(size >= 21 + HealthQrCode.QuietZone * 2);
        for (int i = 0; i < HealthQrCode.QuietZone; i++)
        {
            for (int n = 0; n < size; n++)
            {
                Assert.False(modules[i, n]);
                Assert.False(modules[size - 1 - i, n]);
                Assert.False(modules[n, i]);
                Assert.False(modules[n, size - 1 - i]);
            }
        }

        var sameModules = HealthQrCode.Modules(payload);
        Assert.Equal(size, sameModules.GetLength(0));
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
                Assert.Equal(modules[y, x], sameModules[y, x]);
        }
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

    private static HealthStatusInputs HealthyInputs(
        bool includeInternet = false,
        NetworkInternetResult? internet = null) =>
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
            InternetTestResult: internet,
            InternetEmployeeCount: 1,
            IncludeInternetTest: includeInternet);

    private static NetworkInternetResult FastInternet()
    {
        var samples = new[]
        {
            new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 12),
            new NetworkStabilitySample(NetworkStabilityPhase.DownloadLoad, true, 18),
            new NetworkStabilitySample(NetworkStabilityPhase.UploadLoad, true, 16)
        };
        return NetworkInternetTest.Compose(samples, 200, 80, 1000, 1000);
    }
}
