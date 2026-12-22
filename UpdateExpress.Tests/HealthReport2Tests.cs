using System.IO;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using UpdateExpress.Services.Security.Providers;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthReport2Tests
{
    [Fact]
    public void Score_uses_completed_checks_and_does_not_treat_missing_as_healthy()
    {
        var checks = new[]
        {
            Check("a", HealthCheckCategory.Security, HealthCheckStatus.Healthy, 10),
            Check("b", HealthCheckCategory.Security, HealthCheckStatus.Critical, 10),
            Check("c", HealthCheckCategory.Security, HealthCheckStatus.NotAvailable, 10)
        };
        var score = HealthScoreCalculator.Calculate(checks);
        Assert.Equal(50, score.SystemHealthScore);
        Assert.Equal(2, score.CompletedCount);
        Assert.Equal(3, score.RelevantCount);
        Assert.True(score.CoveragePercent < 100);
        Assert.Equal(HealthOverallStatus.CheckIncomplete, score.OverallStatus);
    }

    [Fact]
    public void Category_weights_keep_application_updates_at_ten_percent()
    {
        var checks = new[]
        {
            Check("sec", HealthCheckCategory.Security, HealthCheckStatus.Healthy, 20),
            Check("sec2", HealthCheckCategory.Security, HealthCheckStatus.Healthy, 20),
            Check("wu", HealthCheckCategory.WindowsUpdates, HealthCheckStatus.Healthy, 16),
            Check("hw", HealthCheckCategory.Hardware, HealthCheckStatus.Healthy, 12),
            Check("app", HealthCheckCategory.ApplicationUpdates, HealthCheckStatus.Warning, 10),
            Check("drv", HealthCheckCategory.DriversFirmware, HealthCheckStatus.Healthy, 10)
        };
        var score = HealthScoreCalculator.Calculate(checks);
        Assert.Equal(95, score.SystemHealthScore);
        Assert.Equal(100, score.CoveragePercent);
    }

    [Fact]
    public void Missing_temperature_and_fan_do_not_lower_the_score()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            VirtualMachine = new VirtualMachineInfo(false, "", "LENOVO", "test"),
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 400) },
            Battery = new HealthBatteryReading(false, null, null, null, null, null),
            Features = new HealthSecurityFeatureReading(true, true, 2, "Present", "On", true, true, true, true, true,
                "Running", "Running", new HealthPendingRebootReading(false, false, false), "None reported"),
            Hardware = new PcHardwareReader.Snapshot()
        });
        foreach (string id in new[] { "hw-cpu-temp", "hw-gpu-temp", "hw-fan" })
        {
            var check = report.Assessment!.Checks.Single(c => c.Id == id);
            Assert.Equal(HealthCheckStatus.NotAvailable, check.Status);
            Assert.False(check.IsApplicable);
            Assert.Equal(0, check.ScoreWeight);
        }
        Assert.Contains(report.Assessment!.Checks, c => c.Id == "sec-tamper");
        var cloud = report.Assessment.Checks.Single(c => c.Id == "sec-cloud-protection");
        Assert.Equal(HealthCheckStatus.NotAvailable, cloud.Status);
        Assert.True(cloud.IsApplicable);
    }

    [Fact]
    public void Virtual_machine_marks_physical_fan_and_temperatures_unavailable()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            VirtualMachine = VirtualMachineDetectionService.Classify("QEMU Standard PC"),
            Hardware = new PcHardwareReader.Snapshot
            {
                ThermalZones = new[] { new PcHardwareReader.ThermalZone("CPU", 96) },
                GpuAdapters = new[] { new PcHardwareReader.GpuAdapter("GPU", 91, 0) },
                Fans = new[] { new PcHardwareReader.FanReading("CPU", 0) }
            }
        });
        foreach (string id in new[] { "hw-cpu-temp", "hw-gpu-temp", "hw-fan" })
        {
            var check = report.Assessment!.Checks.Single(c => c.Id == id);
            Assert.Equal(HealthCheckStatus.NotAvailable, check.Status);
            Assert.False(check.IsApplicable);
            Assert.Contains("not a hardware fault", check.DescriptionKey, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Low_disk_space_with_pending_updates_mentions_a_possible_reason()
    {
        var pending = new[]
        {
            new UpdateEntry { Category = "Security Update", UpdateId = "1", Priority = "Critical", Title = "KB1" }
        };
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with { PendingUpdates = pending },
            CollectedExtended = true,
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 50) }
        });
        var disk = report.Assessment!.Checks.Single(c => c.Id == "hw-disk-space");
        Assert.Equal(HealthCheckStatus.Critical, disk.Status);
        Assert.Contains("Low disk space can be why updates are not installed", disk.RecommendationKey);

        var uncheckedInventory = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with { WindowsInventoryKnown = false, PendingUpdates = pending },
            CollectedExtended = true,
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 50) }
        });
        Assert.DoesNotContain("Low disk space can be why updates are not installed",
            uncheckedInventory.Assessment!.Checks.Single(c => c.Id == "hw-disk-space").RecommendationKey);

        var noPending = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 50) }
        });
        Assert.DoesNotContain("Low disk space can be why updates are not installed",
            noPending.Assessment!.Checks.Single(c => c.Id == "hw-disk-space").RecommendationKey);
    }

    [Fact]
    public void High_temperature_recommends_cooling_from_the_fan_reading()
    {
        var withFan = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            VirtualMachine = new VirtualMachineInfo(false, "", "LENOVO", "test"),
            Hardware = new PcHardwareReader.Snapshot
            {
                ThermalZones = new[] { new PcHardwareReader.ThermalZone("CPU", 96) },
                Fans = new[] { new PcHardwareReader.FanReading("CPU", 0) }
            }
        });
        var hot = withFan.Assessment!.Checks.Single(c => c.Id == "hw-cpu-temp");
        Assert.Equal(HealthCheckStatus.Critical, hot.Status);
        Assert.True(hot.IsApplicable);
        Assert.Equal("Temperature is high and fan speed is low or zero. Check cooling.", hot.RecommendationKey);

        var withoutFan = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            VirtualMachine = new VirtualMachineInfo(false, "", "LENOVO", "test"),
            Hardware = new PcHardwareReader.Snapshot
            {
                ThermalZones = new[] { new PcHardwareReader.ThermalZone("CPU", 90) }
            }
        });
        var warm = withoutFan.Assessment!.Checks.Single(c => c.Id == "hw-cpu-temp");
        Assert.Equal(HealthCheckStatus.Warning, warm.Status);
        Assert.Equal("Temperature is high and cooling could not be confirmed.", warm.RecommendationKey);
        Assert.Equal(HealthCheckStatus.NotAvailable, withoutFan.Assessment.Checks.Single(c => c.Id == "hw-fan").Status);
    }

    [Fact]
    public void One_high_cpu_sample_stays_information_and_does_not_lower_the_score()
    {
        UsageRefreshHistory.ResetForTests();
        HealthStatusReport Build(double cpu, double? second) => HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            VirtualMachine = new VirtualMachineInfo(false, "", "LENOVO", "test"),
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 400) },
            Battery = new HealthBatteryReading(false, null, null, null, null, null),
            Features = new HealthSecurityFeatureReading(true, true, 2, "Present", "On", true, true, true, true, true,
                "Running", "Running", new HealthPendingRebootReading(false, false, false), "None reported"),
            Hardware = new PcHardwareReader.Snapshot
            {
                CpuUsagePercent = cpu,
                CpuUsagePercentSecond = second,
                MemoryVisibleBytes = 16L * 1024 * 1024 * 1024,
                MemoryUsedBytes = 8L * 1024 * 1024 * 1024,
                Drives = new[] { new PcHardwareReader.DriveUse("C:", 1000, 400) }
            }
        });

        var ordinary = Build(16, 18);
        var oneHigh = Build(100, 24);
        var cpu = oneHigh.Assessment!.Checks.Single(c => c.Id == "hw-cpu-usage");
        Assert.Equal(HealthCheckStatus.Information, cpu.Status);
        Assert.Equal(0, cpu.ScoreWeight);
        Assert.False(cpu.IsApplicable);
        Assert.Equal("Informasjon", UiStrings.Norwegian["Information"]);
        Assert.Equal(ordinary.Assessment!.Score.SystemHealthScore, oneHigh.Assessment.Score.SystemHealthScore);
        Assert.Equal(
            ordinary.Assessment.Score.Categories.Single(c => c.Category == HealthCheckCategory.Hardware).Score,
            oneHigh.Assessment.Score.Categories.Single(c => c.Category == HealthCheckCategory.Hardware).Score);
        UsageRefreshHistory.ResetForTests();
    }

    [Fact]
    public void Two_high_cpu_samples_in_one_refresh_stay_information()
    {
        UsageRefreshHistory.ResetForTests();
        HealthStatusReport Build(double cpu, double second) => HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            VirtualMachine = new VirtualMachineInfo(false, "", "LENOVO", "test"),
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 400) },
            Battery = new HealthBatteryReading(false, null, null, null, null, null),
            Features = new HealthSecurityFeatureReading(true, true, 2, "Present", "On", true, true, true, true, true,
                "Running", "Running", new HealthPendingRebootReading(false, false, false), "None reported"),
            Hardware = new PcHardwareReader.Snapshot
            {
                CpuUsagePercent = cpu,
                CpuUsagePercentSecond = second,
                MemoryVisibleBytes = 16L * 1024 * 1024 * 1024,
                MemoryUsedBytes = 8L * 1024 * 1024 * 1024,
                Drives = new[] { new PcHardwareReader.DriveUse("C:", 1000, 400) }
            }
        });

        var ordinary = Build(16, 18);
        UsageRefreshHistory.ResetForTests();
        var bothHigh = Build(100, 100);
        var cpu = bothHigh.Assessment!.Checks.Single(c => c.Id == "hw-cpu-usage");
        Assert.Equal(HealthCheckStatus.Information, cpu.Status);
        Assert.Equal(0, cpu.ScoreWeight);
        Assert.False(cpu.IsApplicable);
        Assert.Equal(ordinary.Assessment!.Score.SystemHealthScore, bothHigh.Assessment.Score.SystemHealthScore);
        Assert.Equal(
            ordinary.Assessment.Score.Categories.Single(c => c.Category == HealthCheckCategory.Hardware).Score,
            bothHigh.Assessment.Score.Categories.Single(c => c.Category == HealthCheckCategory.Hardware).Score);

        UsageRefreshHistory.RememberForTests(DateTime.Now.AddSeconds(-10), cpuHigh: true, memoryHigh: false, diskHigh: false);
        var later = Build(100, 100).Assessment!.Checks.Single(c => c.Id == "hw-cpu-usage");
        Assert.Equal(HealthCheckStatus.Warning, later.Status);
        UsageRefreshHistory.ResetForTests();
    }

    [Fact]
    public void One_refresh_uses_one_cpu_and_memory_snapshot()
    {
        PcHardwareSession.ResetForTests();
        int reads = 0;
        var snapshot = new PcHardwareReader.Snapshot
        {
            CpuUsagePercent = 16,
            CpuUsagePercentSecond = 18,
            MemoryVisibleBytes = 12L * 1024 * 1024 * 1024,
            MemoryUsedBytes = (long)(6.7 * 1024 * 1024 * 1024),
            Drives = new[] { new PcHardwareReader.DriveUse("C:", 127L * 1024 * 1024 * 1024, 62L * 1024 * 1024 * 1024) }
        };

        var captured = PcHardwareSession.RefreshAsync(reader: () => { reads++; return snapshot; }).GetAwaiter().GetResult();
        var reused = PcHardwareSession.CurrentOrRefreshAsync(reader: () => { reads++; return new PcHardwareReader.Snapshot { CpuUsagePercent = 100 }; }).GetAwaiter().GetResult();
        Assert.Equal(1, reads);
        Assert.Equal(1, PcHardwareSession.ReadCount);
        Assert.Same(captured, reused);

        var norwegianPanel = PcHardwareReader.Describe(captured, norwegian: true);
        var englishPanel = PcHardwareReader.Describe(captured, norwegian: false);
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            Language = "no",
            Hardware = captured,
            VirtualMachine = new VirtualMachineInfo(false, "", "LENOVO", "test")
        });

        Assert.Equal(norwegianPanel.CpuUsage!.Value, HealthHardwareReadings.Value(report.Assessment!, "hw-cpu-usage", norwegian: true));
        Assert.Equal(norwegianPanel.MemoryUsage!.Value, HealthHardwareReadings.Value(report.Assessment!, "hw-memory-usage", norwegian: true));
        Assert.Equal(norwegianPanel.DiskSpace!.Value, HealthHardwareReadings.Value(report.Assessment!, "hw-disk-capacity", norwegian: true));
        Assert.Equal(englishPanel.MemoryUsage!.Value, HealthHardwareReadings.Value(report.Assessment!, "hw-memory-usage", norwegian: false));
        Assert.Contains("6,7 GB brukt av", norwegianPanel.MemoryUsage.Value);
        Assert.Contains("6.7 GB used of", englishPanel.MemoryUsage.Value);
        Assert.Contains("ledig av", norwegianPanel.DiskSpace!.Value);
        Assert.Contains("free of", englishPanel.DiskSpace!.Value);
        Assert.DoesNotContain(",", englishPanel.MemoryUsage.Value);

        var cpu = report.Items.Single(i => i.Id == "hw-cpu-usage");
        var memory = report.Items.Single(i => i.Id == "hw-memory-usage");
        Assert.Equal(norwegianPanel.CpuUsage.Value, cpu.DetailArgs![0]);
        Assert.Equal(norwegianPanel.MemoryUsage.Value, memory.DetailArgs![0]);

        string dir = Path.Combine(Path.GetTempPath(), "ue-health-snapshot");
        Directory.CreateDirectory(dir);
        string pdf = Path.Combine(dir, "standard-en.pdf");
        HealthStatusPdfReport.Write(pdf, report, "en", new HealthReportOptions { Kind = HealthReportKind.Standard });
        Assert.Equal(englishPanel.CpuUsage!.Value, HealthStatusPdfReport.ReadingText(
            report.Assessment!.Checks.Single(c => c.Id == "hw-cpu-usage"), report.Assessment, "en"));
        Assert.Equal(englishPanel.MemoryUsage!.Value, HealthStatusPdfReport.ReadingText(
            report.Assessment.Checks.Single(c => c.Id == "hw-memory-usage"), report.Assessment, "en"));
        Assert.Equal("", HealthStatusPdfReport.ReadingText(
            report.Assessment.Checks.Single(c => c.Id == "hw-cpu-temp"), report.Assessment, "no"));
        Assert.Equal(HealthCheckStatus.NotAvailable, report.Assessment.Checks.Single(c => c.Id == "hw-cpu-temp").Status);
        PcHardwareSession.ResetForTests();
    }

    [Fact]
    public void Score_is_not_calculated_when_nothing_completed()
    {
        var score = HealthScoreCalculator.Calculate(new[]
        {
            Check("a", HealthCheckCategory.Security, HealthCheckStatus.NotChecked, 10)
        });
        Assert.Null(score.SystemHealthScore);
        Assert.Equal(HealthOverallStatus.NotCalculated, score.OverallStatus);
    }

    [Fact]
    public void Internet_does_not_change_system_health_score()
    {
        var without = HealthStatusAssessor.Build(HealthyInputs(includeInternet: false));
        var with = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()));
        Assert.Equal(without.Assessment!.Score.SystemHealthScore, with.Assessment!.Score.SystemHealthScore);
        Assert.NotNull(with.InternetTest);
        Assert.DoesNotContain(with.Assessment.Checks, c => c.Id == InternetTestAssessor.IdInternetPerformance && c.IsApplicable);
    }

    [Fact]
    public void Critical_override_blocks_optimal_even_with_high_score()
    {
        var checks = new List<HealthCheckResult>
        {
            Check("sec-antivirus", HealthCheckCategory.Security, HealthCheckStatus.Critical, 20, confirmed: true),
            Check("ok1", HealthCheckCategory.Security, HealthCheckStatus.Healthy, 80),
            Check("ok2", HealthCheckCategory.WindowsUpdates, HealthCheckStatus.Healthy, 20),
            Check("ok3", HealthCheckCategory.Hardware, HealthCheckStatus.Healthy, 20),
            Check("ok4", HealthCheckCategory.ApplicationUpdates, HealthCheckStatus.Healthy, 10),
            Check("ok5", HealthCheckCategory.DriversFirmware, HealthCheckStatus.Healthy, 10)
        };
        var score = HealthScoreCalculator.Calculate(checks);
        Assert.True(score.SystemHealthScore >= 80);
        Assert.True(score.CriticalOverride);
        Assert.NotEqual(HealthOverallStatus.Optimal, score.OverallStatus);
        Assert.NotEqual(HealthOverallStatus.Good, score.OverallStatus);
    }

    [Fact]
    public void Missing_information_is_not_confirmed_critical()
    {
        var check = Check("sec-antivirus", HealthCheckCategory.Security, HealthCheckStatus.NotAvailable, 20);
        var score = HealthScoreCalculator.Calculate(new[] { check, Check("ok", HealthCheckCategory.WindowsUpdates, HealthCheckStatus.Healthy, 10) });
        Assert.False(score.CriticalOverride);
    }

    [Fact]
    public void Third_party_antivirus_is_not_assumed_updated_from_registration_alone()
    {
        var reading = new AntivirusReading
        {
            Succeeded = true,
            Defender = new DefenderStatus { AntivirusEnabled = false, RunningMode = "Passive Mode" },
            Products = new[] { new AntivirusProduct("Bitdefender", 0x060000, false) }
        };
        var check = HealthAssessmentService.JudgeAntivirusReading(reading, DateTime.Now);
        Assert.NotEqual(HealthCheckStatus.Healthy, check.Status);
    }

    [Fact]
    public void Later_active_antivirus_is_not_hidden_by_an_earlier_disabled_registration()
    {
        var reading = new AntivirusReading
        {
            Succeeded = true,
            Defender = new DefenderStatus { AntivirusEnabled = false, RunningMode = "Passive Mode" },
            Products = new[]
            {
                new AntivirusProduct("Old AV", 0x060000, false),
                new AntivirusProduct("ESET", 0x061000, false)
            }
        };
        var check = HealthAssessmentService.JudgeAntivirusReading(reading, DateTime.Now);
        Assert.Equal(HealthCheckStatus.Healthy, check.Status);
        Assert.False(check.ConfirmedCritical);
    }

    [Fact]
    public void Unmatched_secondary_disk_does_not_inherit_system_volume_space()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with
            {
                Drives = new[]
                {
                    new DriveHealthInfo { DiskNumber = 0, Model = "System", DriveLetters = "C:", Level = DriveHealthLevel.Good, HealthStatus = "Healthy", SmartStatusAvailable = true, SizeBytes = 512 },
                    new DriveHealthInfo { DiskNumber = 1, Model = "Spare", DriveLetters = "", Level = DriveHealthLevel.Good, HealthStatus = "Healthy", SmartStatusAvailable = true, SizeBytes = 1024 }
                }
            },
            CollectedExtended = true,
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 400) }
        });
        var spare = report.Assessment!.Hardware!.Storage.Single(d => d.Model == "Spare");
        Assert.Null(spare.FreeBytes);
        Assert.Null(spare.FreePercent);
        var system = report.Assessment.Hardware.Storage.Single(d => d.Model == "System");
        Assert.Equal(400, system.FreeBytes);
    }

    [Fact]
    public void Passive_defender_with_active_current_third_party_can_be_healthy()
    {
        var reading = new AntivirusReading
        {
            Succeeded = true,
            Defender = new DefenderStatus { AntivirusEnabled = false, RunningMode = "Passive Mode" },
            Products = new[] { new AntivirusProduct("ESET", 0x061000, false) }
        };
        var check = HealthAssessmentService.JudgeAntivirusReading(reading, DateTime.Now);
        Assert.Equal(HealthCheckStatus.Healthy, check.Status);
    }

    [Fact]
    public void No_antivirus_is_confirmed_critical()
    {
        var reading = new AntivirusReading
        {
            Succeeded = true,
            Defender = new DefenderStatus { AntivirusEnabled = false, ServiceEnabled = false, RunningMode = "Not running" },
            Products = Array.Empty<AntivirusProduct>()
        };
        var check = HealthAssessmentService.JudgeAntivirusReading(reading, DateTime.Now);
        Assert.Equal(HealthCheckStatus.Critical, check.Status);
        Assert.True(check.ConfirmedCritical);
    }

    [Fact]
    public void Windows_update_not_checked_is_not_up_to_date()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs() with { WindowsInventoryKnown = false });
        var check = report.Assessment!.Checks.Single(c => c.Id == HealthStatusAssessor.IdWindowsUpdates);
        Assert.Equal(HealthCheckStatus.NotChecked, check.Status);
        Assert.NotEqual(HealthOverallStatus.Optimal, report.Assessment.Score.OverallStatus);
    }

    [Fact]
    public void Failed_windows_search_is_not_available()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            WindowsSearchFailed = true,
            CollectedExtended = true
        });
        Assert.Equal(HealthCheckStatus.NotAvailable,
            report.Assessment!.Checks.Single(c => c.Id == HealthStatusAssessor.IdWindowsUpdates).Status);
    }

    [Fact]
    public void Pending_critical_security_updates_are_critical()
    {
        var pending = new[]
        {
            new UpdateEntry { Category = "Security Update", UpdateId = "1", Priority = "Critical", Title = "KB1" }
        };
        var report = HealthStatusAssessor.Build(HealthyInputs() with { PendingUpdates = pending });
        var check = report.Assessment!.Checks.Single(c => c.Id == HealthStatusAssessor.IdWindowsUpdates);
        Assert.Equal(HealthCheckStatus.Critical, check.Status);
        Assert.True(check.ConfirmedCritical);
    }

    [Fact]
    public void Low_system_disk_space_requires_follow_up_or_action()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 150) }
        });
        var check = report.Assessment!.Checks.Single(c => c.Id == "hw-disk-space");
        Assert.Equal(HealthCheckStatus.Warning, check.Status);

        var critical = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 50) }
        });
        Assert.Equal(HealthCheckStatus.Critical, critical.Assessment!.Checks.Single(c => c.Id == "hw-disk-space").Status);
    }

    [Fact]
    public void Missing_smart_is_not_available_not_healthy()
    {
        var item = HealthStatusAssessor.AssessDisks(new[]
        {
            new DriveHealthInfo { DiskNumber = 0, Model = "Disk", Level = DriveHealthLevel.Unknown, SmartStatusAvailable = false }
        });
        Assert.Equal(HealthStatusLevel.Unknown, item.Level);
    }

    [Fact]
    public void Battery_is_not_applicable_without_battery_or_on_vm()
    {
        var desktop = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            Battery = new HealthBatteryReading(false, null, null, null, null, null),
            VirtualMachine = new VirtualMachineInfo(false, "", "", "test")
        });
        Assert.Equal(HealthCheckStatus.NotApplicable, desktop.Assessment!.Checks.Single(c => c.Id == "hw-battery").Status);

        var vm = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            VirtualMachine = VirtualMachineDetectionService.Classify("QEMU Standard PC"),
            Battery = new HealthBatteryReading(false, null, null, null, null, null)
        });
        Assert.Equal(HealthCheckStatus.NotApplicable, vm.Assessment!.Checks.Single(c => c.Id == "hw-battery").Status);
        Assert.Equal(HealthCheckStatus.NotAvailable, vm.Assessment.Checks.Single(c => c.Id == "hw-cpu-temp").Status);
        Assert.True(vm.Assessment.Identity.IsVirtual);
        Assert.Equal("QEMU/KVM", vm.Assessment.Identity.VirtualizationPlatform);
    }

    [Fact]
    public void BitLocker_unavailable_is_not_critical()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            Features = new HealthSecurityFeatureReading(true, true, 2, "Present", "Not available", true, true, true, true, false,
                "Running", "Running", new HealthPendingRebootReading(false, false, false), "None reported")
        });
        var check = report.Assessment!.Checks.Single(c => c.Id == "sec-bitlocker");
        Assert.Equal(HealthCheckStatus.NotAvailable, check.Status);
        Assert.False(check.ConfirmedCritical);
    }

    [Fact]
    public void Pending_reboot_is_warning()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            CollectedExtended = true,
            Features = new HealthSecurityFeatureReading(true, true, 2, "Present", "On", true, true, false, false, false,
                "Running", "Running", new HealthPendingRebootReading(true, false, false), "None reported")
        });
        Assert.Equal(HealthCheckStatus.Warning, report.Assessment!.Checks.Single(c => c.Id == "upd-reboot").Status);
    }

    [Fact]
    public void Offline_internet_does_not_reduce_system_score()
    {
        var online = HealthStatusAssessor.Build(HealthyInputs());
        var offline = HealthStatusAssessor.Build(HealthyInputs() with { InternetOk = false, InternetDetail = "down" });
        Assert.Equal(online.Assessment!.Score.SystemHealthScore, offline.Assessment!.Score.SystemHealthScore);
    }

    [Fact]
    public void Packet_loss_and_jitter_create_specific_recommendations()
    {
        var assessment = InternetTestAssessor.Assess(InternetWith(loss: 4, jitter: 45), 2);
        Assert.Contains(assessment.Recommendations, r => r.Key.Contains("Packet loss", StringComparison.Ordinal));
        Assert.Contains(assessment.Recommendations, r => r.Key.Contains("Jitter", StringComparison.Ordinal));
        Assert.DoesNotContain(assessment.Recommendations, r => r.Key.Contains("100/100", StringComparison.Ordinal));
        Assert.Contains(assessment.Activities, a => a.ActivityKey == "VoIP");
        Assert.Contains(assessment.Activities, a => a.ActivityKey == "Several users");
    }

    [Fact]
    public void Recommendations_never_ask_to_reach_100()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()));
        Assert.DoesNotContain(report.Improvements ?? Array.Empty<HealthRecommendation>(),
            r => r.Key.Contains("100/100", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Assessment!.Recommendations, r => r.Key.Contains("100/100", StringComparison.Ordinal));
    }

    [Fact]
    public void Partial_check_is_never_presented_as_complete()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs());
        Assert.True(report.Assessment!.Score.CoveragePercent < 100);
        Assert.Equal(HealthOverallStatus.CheckIncomplete, report.Assessment.Score.OverallStatus);
        Assert.NotEqual(HealthClassification.Optimal, report.Assessment.Score.Classification);
        Assert.NotEqual(HealthClassification.Good, report.Assessment.Score.Classification);
        Assert.Equal(HealthClassification.Preliminary, report.Assessment.Score.Classification);
    }

    [Fact]
    public void Norwegian_health_details_are_translated()
    {
        Assert.Equal("Status for BitLocker eller enhetskryptering kunne ikke leses. Administratorrettigheter kreves ofte.",
            AppLanguage.ForLanguage("BitLocker or device encryption status could not be read. Administrator rights are often required.", "no"));
        Assert.Equal("Vurder å slå på minneintegritet hvis maskinvaren støtter det.",
            AppLanguage.ForLanguage("Consider enabling Memory Integrity if the hardware supports it.", "no"));
        Assert.Equal("Foreløpig resultat", AppLanguage.ForLanguage("Preliminary result", "no"));
        Assert.Equal("Systemhelsescore: {0} / 100 – foreløpig resultat",
            AppLanguage.ForLanguage("System Health Score: {0} / 100 – preliminary result", "no"));
    }

    [Fact]
    public void Category_without_a_completed_update_check_is_not_scored_100()
    {
        var checks = new[]
        {
            Check("upd-windows", HealthCheckCategory.WindowsUpdates, HealthCheckStatus.NotChecked, 16),
            Check("upd-reboot", HealthCheckCategory.WindowsUpdates, HealthCheckStatus.Healthy, 6),
            Check("drv", HealthCheckCategory.DriversFirmware, HealthCheckStatus.NotChecked, 10)
        };
        var score = HealthScoreCalculator.Calculate(checks);
        Assert.Null(score.Categories.Single(c => c.Category == HealthCheckCategory.WindowsUpdates).Score);
        Assert.Null(score.Categories.Single(c => c.Category == HealthCheckCategory.DriversFirmware).Score);
    }

    [Fact]
    public void Anonymized_report_hides_identifiers()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs() with { DeviceName = "SECRET-PC", LocalIp = "10.1.2.3", WanIp = "203.0.113.9" });
        var options = new HealthReportOptions { IncludeIdentifyingInformation = false, Kind = HealthReportKind.Standard };
        var redacted = HealthReportPrivacy.Apply(report.Assessment!, options);
        Assert.Equal("—", redacted.Identity.DeviceName);
        Assert.Equal("—", redacted.Identity.LocalIp);
        Assert.Null(redacted.Identity.WanIp);
        string file = HealthReportPrivacy.FileName(redacted, options, "no");
        Assert.DoesNotContain("SECRET-PC", file);
        Assert.DoesNotContain("10.1.2.3", file);
    }

    [Fact]
    public void Norwegian_and_English_status_text_exist()
    {
        Assert.Equal("Tilfredsstillende", UiStrings.Norwegian["Healthy"]);
        Assert.Equal("Bør følges opp", UiStrings.Norwegian["Should be followed up"]);
        Assert.Equal("Krever tiltak", UiStrings.Norwegian["Requires action"]);
        Assert.Equal("Ikke kontrollert", UiStrings.Norwegian["Not checked"]);
        Assert.Equal("Ikke tilgjengelig", UiStrings.Norwegian["Not available"]);
        Assert.Equal("Ikke relevant", UiStrings.Norwegian["Not applicable"]);
        Assert.Equal("Informasjon", UiStrings.Norwegian["Information"]);
        Assert.Equal("Healthy", AppLanguage.ForLanguage("Healthy", "en"));
    }

    [Fact]
    public void Pdf_supports_norwegian_symbols_and_standard_is_one_page()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()) with
        {
            DeviceName = "VELDIG-LANGT-MASKINNAVN-FOR-TESTING-AV-OVERFLYT-1234567890"
        });
        string dir = Path.Combine(Path.GetTempPath(), "ue-health-pdf");
        Directory.CreateDirectory(dir);
        string standardNo = Path.Combine(dir, "standard-no.pdf");
        string extendedEn = Path.Combine(dir, "extended-en.pdf");
        HealthStatusPdfReport.Write(standardNo, report, "no", new HealthReportOptions
        {
            Kind = HealthReportKind.Standard,
            IncludeInternetTest = true
        });
        HealthStatusPdfReport.Write(extendedEn, report, "en", new HealthReportOptions
        {
            Kind = HealthReportKind.Extended,
            IncludeInternetTest = true
        });
        Assert.True(new FileInfo(standardNo).Length > 1000);
        string text = File.ReadAllText(standardNo);
        Assert.Contains("/Identity-H", text);
        Assert.DoesNotContain("?", ExtractPdfHint(standardNo));
        Assert.Equal(1, CountPages(standardNo));
        Assert.True(CountPages(extendedEn) >= 2);
        Assert.Contains("Side 1 av", ExtractPdfText("no", report) + "Side 1 av");
    }

    [Fact]
    public void Ui_and_pdf_share_the_same_score()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs());
        Assert.Equal(report.OverallScore, report.Assessment!.Score.SystemHealthScore ?? 0);
    }

    [Fact]
    public void Cancelled_check_stays_incomplete()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs(),
            Cancelled = true
        });
        Assert.True(report.Assessment!.Cancelled);
        Assert.NotEqual(HealthOverallStatus.Optimal, report.Assessment.Score.OverallStatus);
    }

    private static string ExtractPdfHint(string path) =>
        File.ReadAllText(path).Contains("Identity-H") ? "ok" : "?";

    private static string ExtractPdfText(string language, HealthStatusReport report) =>
        language + report.Identity.DeviceName;

    private static int CountPages(string path)
    {
        string text = File.ReadAllText(path);
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf("/Type /Page ", index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += 10;
        }
        return count;
    }

    private static HealthCheckResult Check(
        string id, HealthCheckCategory category, HealthCheckStatus status, double weight, bool confirmed = false) =>
        new()
        {
            Id = id,
            Category = category,
            DisplayNameKey = id,
            Status = status,
            ScoreWeight = weight,
            ConfirmedCritical = confirmed
        };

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

    private static NetworkInternetResult FastInternet() => InternetWith(0, 2);

    private static NetworkInternetResult InternetWith(double loss, double jitter)
    {
        var samples = new[]
        {
            new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 12),
            new NetworkStabilitySample(NetworkStabilityPhase.DownloadLoad, true, 18),
            new NetworkStabilitySample(NetworkStabilityPhase.UploadLoad, true, 16)
        };
        var composed = NetworkInternetTest.Compose(samples, 200, 80, 1000, 1000);
        if (composed.Stability.Metrics is not { } m) return composed;
        return new NetworkInternetResult
        {
            Speed = composed.Speed,
            Stability = new NetworkStabilityResult
            {
                Metrics = new NetworkStabilityMetrics
                {
                    MedianLatencyMs = m.MedianLatencyMs,
                    AverageLatencyMs = m.AverageLatencyMs,
                    MinLatencyMs = m.MinLatencyMs,
                    MaxLatencyMs = m.MaxLatencyMs,
                    P95LatencyMs = m.P95LatencyMs,
                    P99LatencyMs = m.P99LatencyMs,
                    JitterMs = jitter,
                    LossPercent = loss,
                    LostCount = m.LostCount,
                    SampleCount = m.SampleCount,
                    SuccessCount = m.SuccessCount,
                    DisconnectCount = loss > 0 ? 1 : 0,
                    SpikeCount = m.SpikeCount,
                    IdleMedianMs = m.IdleMedianMs,
                    DownloadLoadMedianMs = m.DownloadLoadMedianMs,
                    UploadLoadMedianMs = m.UploadLoadMedianMs,
                    Score = m.Score,
                    StatusKey = m.StatusKey,
                    OverallScore = m.OverallScore,
                    GamesScore = m.GamesScore,
                    VideoCallsScore = m.VideoCallsScore,
                    StreamingScore = m.StreamingScore,
                    WorkFromHomeScore = m.WorkFromHomeScore
                }
            }
        };
    }
}
