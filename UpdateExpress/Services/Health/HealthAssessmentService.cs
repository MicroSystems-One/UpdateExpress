using UpdateExpress.Models;
using UpdateExpress.Services.Security.Providers;

namespace UpdateExpress.Services.Health;

/// <summary>
/// Shared Health Assessment Engine. UI, PDF, dashboard text, and recommendations
/// all consume the snapshot this service returns.
/// </summary>
internal static class HealthAssessmentService
{
    internal static HealthAssessmentSnapshot Assess(HealthAssessmentInputs input)
    {
        var now = DateTime.Now;
        var vm = input.VirtualMachine ?? VirtualMachineDetectionService.Detect(
            input.Machine?.Manufacturer, input.Machine?.Model);
        bool isVirtual = vm.IsVirtual == true;

        var checks = new List<HealthCheckResult>();
        checks.AddRange(AssessSecurity(input, now, isVirtual));
        checks.AddRange(AssessUpdates(input, now));
        checks.AddRange(AssessHardware(input, now, isVirtual, input.Language == "no"));
        RememberUsageRefresh(input, now);
        checks.Add(AssessConnectivity(input, now));
        int? osBuild = input.Legacy.OsSupport.Name.Contains("Windows 11", StringComparison.OrdinalIgnoreCase)
            ? Windows11Eligibility.FirstWindows11Build
            : null;
        var win11 = HealthStatusAssessor.AssessWindows11(input.Legacy.OsSupport, input.Legacy.Windows11, osBuild);
        if (win11 is not null)
            checks.Add(FromLegacy(win11, HealthCheckCategory.WindowsUpdates, 0, now, "Windows11Eligibility"));

        InternetSpeedAssessment? internet = null;
        HealthInternetSnapshot? internetSnapshot = null;
        if (input.Legacy.IncludeInternetTest)
        {
            internet = InternetTestAssessor.Assess(
                input.Legacy.InternetTestResult,
                input.Legacy.InternetEmployeeCount ?? 1);
            internetSnapshot = new(
                internet,
                input.Network,
                now,
                "",
                "Existing UpdateExpress internet test");
        }

        var score = HealthScoreCalculator.Calculate(checks);
        var recommendations = RecommendationEngine.Build(checks, score, internet);
        var identity = BuildIdentity(input, vm);
        var hardware = BuildHardware(input, isVirtual);
        var security = BuildSecurity(input);

        return new HealthAssessmentSnapshot
        {
            Identity = identity,
            Checks = checks,
            Score = score,
            Recommendations = recommendations,
            GeneratedAt = now,
            ReportId = "HR2-" + now.ToString("yyyyMMdd-HHmmss"),
            AppVersion = SafeVersion(),
            Hardware = hardware,
            Security = security,
            Internet = internetSnapshot,
            PcInfo = input.Legacy.PcInfo,
            HardwareReading = input.Hardware,
            Cancelled = input.Cancelled,
            UsedFreshCheck = true,
            Limitations = Limitations(input, isVirtual)
        };
    }

    internal static HealthAssessmentSnapshot AssessLegacy(HealthStatusInputs legacy) =>
        Assess(new HealthAssessmentInputs { Legacy = legacy });

    private static IEnumerable<HealthCheckResult> AssessSecurity(HealthAssessmentInputs input, DateTime now, bool isVirtual)
    {
        yield return AssessAntivirus(input, now);
        yield return AssessFirewall(input, now);
        yield return AssessLifecycle(input, now);

        if (!input.CollectedExtended)
        {
            yield return Pending("sec-secure-boot", HealthCheckCategory.Security, "Secure Boot", 4, now);
            yield return Pending("sec-tpm", HealthCheckCategory.Security, "TPM", 4, now);
            yield return Pending("sec-bitlocker", HealthCheckCategory.Security, "BitLocker", 3, now);
            yield return Pending("sec-uac", HealthCheckCategory.Security, "UAC", 3, now);
            yield break;
        }

        var features = input.Features;
        yield return AssessSecureBoot(features, now, isVirtual);
        yield return AssessTpm(features, now, isVirtual);
        yield return AssessBitLocker(features, now);
        yield return Flag("sec-uac", "UAC", features?.Uac, expectedOn: true, optional: false, weight: 3, now,
            "HKLM Policies\\System EnableLUA",
            "UAC is enabled.",
            "UAC is disabled.",
            "Turn on User Account Control.");
        yield return Flag("sec-smartscreen", "SmartScreen", features?.SmartScreen, expectedOn: true, optional: true, weight: 2, now,
            "HKLM Explorer SmartScreenEnabled",
            "SmartScreen is enabled.",
            "SmartScreen is disabled.",
            "Review SmartScreen in Windows Security.");
        yield return Flag("sec-hvci", "Memory Integrity", features?.MemoryIntegrity, expectedOn: true, optional: true, weight: 2, now,
            "DeviceGuard HVCI",
            "Memory Integrity is enabled.",
            "Memory Integrity is disabled. This optional protection is not classified as critical.",
            "Consider enabling Memory Integrity if the hardware supports it.");
        yield return Flag("sec-vbs", "Virtualization-based security", features?.Vbs, expectedOn: true, optional: true, weight: 1, now,
            "DeviceGuard EnableVirtualizationBasedSecurity",
            "Virtualization-based security is enabled.",
            "Virtualization-based security is disabled. This optional feature is not classified as critical.",
            "Review virtualization-based security if the organisation requires it.");
        yield return ServiceCheck("sec-wu-service", HealthCheckCategory.WindowsUpdates, "Windows Update Service",
            features?.WindowsUpdateService, 4, now);
        yield return ServiceCheck("sec-wsc-service", HealthCheckCategory.Security, "Windows Security Center Service",
            features?.SecurityCenterService, 2, now);
        yield return AssessTamper(input, now);
        yield return Flag("sec-credential-guard", "Credential Guard", features?.CredentialGuard, expectedOn: true, optional: true, weight: 1, now,
            "DeviceGuard Credential Guard",
            "Credential Guard is enabled.",
            "Credential Guard is disabled. This optional protection is not classified as critical.",
            "Review Credential Guard if the organisation requires it.");
        yield return AssessCloudProtection(input, now);
        yield return AssessScanTime(input, now, "sec-quick-scan", "Last quick scan", input.Antivirus?.Defender?.LastQuickScan,
            "The last quick scan was recorded on {0}.",
            "The last quick scan time could not be read.");
        yield return AssessScanTime(input, now, "sec-full-scan", "Last full scan", input.Antivirus?.Defender?.LastFullScan,
            "The last full scan was recorded on {0}.",
            "The last full scan time could not be read.");
    }

    private static HealthCheckResult AssessTamper(HealthAssessmentInputs input, DateTime now)
    {
        bool? tamper = input.Antivirus?.Defender?.TamperProtected;
        if (tamper is null)
        {
            return Check("sec-tamper", HealthCheckCategory.Security, "Tamper Protection", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "On",
                "Tamper Protection status could not be read.",
                "Open Windows Security and review Tamper Protection.",
                "Get-MpComputerStatus", now, 2);
        }

        return tamper == true
            ? Check("sec-tamper", HealthCheckCategory.Security, "Tamper Protection", HealthCheckStatus.Healthy,
                HealthCheckSeverity.None, "On", "On", "Tamper Protection is enabled.", null, "Get-MpComputerStatus", now, 2)
            : Check("sec-tamper", HealthCheckCategory.Security, "Tamper Protection", HealthCheckStatus.Warning,
                HealthCheckSeverity.Medium, "Off", "On",
                "Tamper Protection is disabled. This optional protection is not classified as critical.",
                "Turn on Tamper Protection in Windows Security.", "Get-MpComputerStatus", now, 2);
    }

    private static HealthCheckResult AssessCloudProtection(HealthAssessmentInputs input, DateTime now)
    {
        if (DefenderStatusWasRead(input) && !DefenderProtectionApplies(input))
        {
            return Check("sec-cloud-protection", HealthCheckCategory.Security, "Cloud-delivered protection",
                HealthCheckStatus.NotApplicable, HealthCheckSeverity.None, "", "",
                "Cloud-delivered protection from Microsoft Defender is not the active antivirus protection.",
                null, "Get-MpComputerStatus", now, 0,
                applicability: HealthCheckApplicability.NotApplicable);
        }

        bool? enabled = input.Antivirus?.Defender?.CloudProtection;
        if (enabled is null)
        {
            return Check("sec-cloud-protection", HealthCheckCategory.Security, "Cloud-delivered protection",
                HealthCheckStatus.NotAvailable, HealthCheckSeverity.None, "", "On",
                "Cloud-delivered protection status could not be read.",
                "Open Windows Security and review cloud-delivered protection.",
                "Get-MpComputerStatus", now, 2);
        }

        return enabled == true
            ? Check("sec-cloud-protection", HealthCheckCategory.Security, "Cloud-delivered protection",
                HealthCheckStatus.Healthy, HealthCheckSeverity.None, "On", "On",
                "Cloud-delivered protection is enabled.", null, "Get-MpComputerStatus", now, 2)
            : Check("sec-cloud-protection", HealthCheckCategory.Security, "Cloud-delivered protection",
                HealthCheckStatus.Warning, HealthCheckSeverity.Medium, "Off", "On",
                "Cloud-delivered protection is disabled. This optional protection is not classified as critical.",
                "Turn on cloud-delivered protection in Windows Security.", "Get-MpComputerStatus", now, 2);
    }

    private static HealthCheckResult AssessScanTime(
        HealthAssessmentInputs input, DateTime now, string id, string name, DateTime? scanned,
        string recorded, string missing)
    {
        if (DefenderStatusWasRead(input) && !DefenderProtectionApplies(input))
        {
            return Check(id, HealthCheckCategory.Security, name, HealthCheckStatus.NotApplicable,
                HealthCheckSeverity.None, "", "",
                "This Defender scan time is not the active antivirus scan history.",
                null, "Get-MpComputerStatus", now, 0,
                applicability: HealthCheckApplicability.NotApplicable);
        }

        if (scanned is DateTime time)
        {
            return Check(id, HealthCheckCategory.Security, name, HealthCheckStatus.Information,
                HealthCheckSeverity.None, time.ToString("dd.MM.yyyy HH:mm"), "",
                recorded, null, "Get-MpComputerStatus", now, 0) with
            {
                DescriptionArgs = new object[] { time.ToString("dd.MM.yyyy HH:mm") }
            };
        }

        return Check(id, HealthCheckCategory.Security, name, HealthCheckStatus.NotAvailable,
            HealthCheckSeverity.None, "", "Recorded scan time",
            missing, "Run the scan from Windows Security if the organisation requires it.",
            "Get-MpComputerStatus", now, 1);
    }

    private static bool DefenderStatusWasRead(HealthAssessmentInputs input) =>
        input.Antivirus?.Defender is not null;

    private static bool DefenderProtectionApplies(HealthAssessmentInputs input) =>
        input.Antivirus?.Defender is { } defender &&
        AntivirusCheckProvider.RoleOf(defender) == DefenderRole.Active;

    private static HealthCheckResult AssessAntivirus(HealthAssessmentInputs input, DateTime now)
    {
        if (input.Antivirus is { Succeeded: true } reading)
            return JudgeAntivirusReading(reading, now);

        var item = HealthStatusAssessor.AssessDefender(input.Legacy.Defender);
        var check = FromLegacy(item, HealthCheckCategory.Security, 20, now, "DefenderStatusReader");
        if (IsPlaceholder(check.DescriptionKey))
        {
            check = check with
            {
                DescriptionKey = item.Level == HealthStatusLevel.Good
                    ? "Microsoft Defender is active and signatures are current."
                    : check.DescriptionKey
            };
        }
        if (item.Level == HealthStatusLevel.Critical &&
            (item.StatusKey is "Protection disabled" or "Antivirus not updated"))
            return check with { ConfirmedCritical = item.StatusKey == "Protection disabled", Severity = HealthCheckSeverity.Critical };
        if (item.StatusKey == "Antivirus not updated")
            return check with { ConfirmedCritical = false, Status = HealthCheckStatus.Critical, Severity = HealthCheckSeverity.High };
        return check;
    }

    internal static HealthCheckResult JudgeAntivirusReading(AntivirusReading reading, DateTime now)
    {
        var defender = reading.Defender;
        var others = (reading.Products ?? Array.Empty<AntivirusProduct>()).Where(p => !p.IsDefender).ToList();
        bool productsKnown = reading.Products is not null;
        var role = AntivirusCheckProvider.RoleOf(defender);

        if (role == DefenderRole.Active && defender is not null)
        {
            var age = defender.SignaturesUpdated is DateTime updated ? now - updated : (TimeSpan?)null;
            if (defender.RealTimeProtectionEnabled == false)
            {
                return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Critical,
                    HealthCheckSeverity.Critical, "Real-time protection off", "On",
                    "Microsoft Defender real-time protection is off.",
                    "Turn on Microsoft Defender real-time protection.",
                    "Get-MpComputerStatus", now, 20, confirmed: true);
            }

            if (age is TimeSpan span && span >= TimeSpan.FromDays(7))
            {
                return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Critical,
                    HealthCheckSeverity.High, defender.SignatureVersion, "Updated within 2 days",
                    "Antivirus signatures are 7 or more days old.",
                    "Update Microsoft Defender security intelligence immediately.",
                    "Get-MpComputerStatus", now, 20);
            }

            if (age is TimeSpan warn && warn >= TimeSpan.FromDays(2))
            {
                return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Warning,
                    HealthCheckSeverity.Medium, defender.SignatureVersion, "Updated within 2 days",
                    "Antivirus signatures are older than 2 days.",
                    "Update Microsoft Defender security intelligence.",
                    "Get-MpComputerStatus", now, 20);
            }

            if (defender.RealTimeProtectionEnabled == true && age is not null)
            {
                return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Healthy,
                    HealthCheckSeverity.None, defender.SignatureVersion, "Updated",
                    "Microsoft Defender is active and signatures are current.",
                    null, "Get-MpComputerStatus", now, 20);
            }
        }

        if (others.Count > 0)
        {
            var decoded = others
                .Select(product => (product.Name, State: HealthSecurityReaders.DecodeProductState(product.State)))
                .ToList();
            string names = string.Join(", ", others.Select(p => p.Name));
            var current = decoded.Where(p => p.State.Enabled == true && p.State.SignaturesCurrent == true).ToList();
            if (current.Count > 0)
            {
                return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Healthy,
                    HealthCheckSeverity.None, string.Join(", ", current.Select(p => p.Name)), "Active and current",
                    "Windows Security Center reports an active third-party antivirus with current signatures. Defender passive mode is expected.",
                    null, "Windows Security Center", now, 20);
            }

            var outdated = decoded.Where(p => p.State.Enabled == true && p.State.SignaturesCurrent == false).ToList();
            if (outdated.Count > 0)
            {
                return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Warning,
                    HealthCheckSeverity.High, string.Join(", ", outdated.Select(p => p.Name)), "Current signatures",
                    "A third-party antivirus is registered as on, but Security Center reports outdated signatures.",
                    "Update the third-party antivirus signatures.",
                    "Windows Security Center", now, 20);
            }

            if (decoded.Any(p => p.State.Enabled == true))
            {
                return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Warning,
                    HealthCheckSeverity.Medium, names, "Verified protection",
                    "A third-party antivirus is registered. Windows cannot independently verify that it is up to date.",
                    "Open the antivirus product and confirm that protection and signatures are current.",
                    "Windows Security Center", now, 20);
            }

            if (decoded.All(p => p.State.Enabled == false))
            {
                return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Critical,
                    HealthCheckSeverity.Critical, names, "Active protection",
                    "A registered antivirus product reports that it is off.",
                    "Turn on the installed antivirus product.",
                    "Windows Security Center", now, 20, confirmed: true);
            }

            return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Warning,
                HealthCheckSeverity.Medium, names, "Verified protection",
                "A third-party antivirus is registered. Windows cannot independently verify that it is up to date.",
                "Open the antivirus product and confirm that protection and signatures are current.",
                "Windows Security Center", now, 20);
        }

        if (role == DefenderRole.Off && productsKnown)
        {
            return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.Critical,
                HealthCheckSeverity.Critical, "Off", "Active protection",
                "No active antivirus protection was confirmed.",
                "Turn on Microsoft Defender or another antivirus product.",
                "Get-MpComputerStatus / Security Center", now, 20, confirmed: true);
        }

        if (!reading.Succeeded || role == DefenderRole.Unread)
        {
            return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "Active protection",
                "Antivirus status could not be verified.",
                "Open Security Overview and refresh Microsoft Defender.",
                "Get-MpComputerStatus", now, 20, error: reading.Failure);
        }

        return Check("sec-antivirus", HealthCheckCategory.Security, "Antivirus", HealthCheckStatus.NotAvailable,
            HealthCheckSeverity.None, "", "Active protection",
            "Antivirus status could not be verified.",
            "Open Security Overview and refresh Microsoft Defender.",
            "Get-MpComputerStatus", now, 20);
    }

    private static HealthCheckResult AssessFirewall(HealthAssessmentInputs input, DateTime now)
    {
        IReadOnlyDictionary<string, bool?> profiles = input.Legacy.FirewallProfiles;
        string active = "";
        string other = "";
        if (input.Firewall is { Succeeded: true } reading)
        {
            profiles = reading.Effective;
            active = reading.InUse is { Count: > 0 } ? string.Join(", ", reading.InUse) : "";
            other = reading.OtherProducts is { Count: > 0 } ? string.Join(", ", reading.OtherProducts) : "";
        }

        var item = HealthStatusAssessor.AssessFirewall(profiles);
        var check = FromLegacy(item, HealthCheckCategory.Security, 15, now, "FirewallStatusReader / FirewallReader");
        if (!string.IsNullOrWhiteSpace(active) || !string.IsNullOrWhiteSpace(other))
        {
            string extra = string.Join(" · ", new[] { active.Length > 0 ? "Active profile: " + active : "", other.Length > 0 ? "Other firewall: " + other : "" }.Where(s => s.Length > 0));
            check = check with { MeasuredValue = extra };
        }

        if (item.Level == HealthStatusLevel.Critical)
            return check with { ConfirmedCritical = true, Severity = HealthCheckSeverity.Critical };

        return check;
    }

    private static HealthCheckResult AssessLifecycle(HealthAssessmentInputs input, DateTime now)
    {
        var os = input.Legacy.OsSupport;
        if (os.Status == "expired")
        {
            return Check("sec-lifecycle", HealthCheckCategory.Security, "Windows lifecycle", HealthCheckStatus.Critical,
                HealthCheckSeverity.Critical, os.Name, "Supported release",
                LocalizedLifecycle(os.Details), "Upgrade to a supported Windows release.",
                "WindowsSupportReader", now, 12, confirmed: true) with { DescriptionArgs = LifecycleArgs(os.Details) };
        }

        if (os.Status == "supported")
        {
            return Check("sec-lifecycle", HealthCheckCategory.Security, "Windows lifecycle", HealthCheckStatus.Healthy,
                HealthCheckSeverity.None, os.Name, "Supported release",
                LocalizedLifecycle(os.Details), null, "WindowsSupportReader", now, 12) with { DescriptionArgs = LifecycleArgs(os.Details) };
        }

        return Check("sec-lifecycle", HealthCheckCategory.Security, "Windows lifecycle", HealthCheckStatus.NotAvailable,
            HealthCheckSeverity.None, os.Name, "Documented support status",
            string.IsNullOrWhiteSpace(os.Details) ? "Windows support status could not be verified." : LocalizedLifecycle(os.Details),
            "Verify the Windows release against Microsoft lifecycle documentation.",
            "WindowsSupportReader", now, 12) with { DescriptionArgs = string.IsNullOrWhiteSpace(os.Details) ? null : LifecycleArgs(os.Details) };
    }

    private static string LocalizedLifecycle(string details)
    {
        if (details.Contains("Standard Microsoft servicing is scheduled through ", StringComparison.Ordinal))
            return "Standard Microsoft servicing is scheduled through {0}. This does not confirm that security updates are installed or that the device is fully protected.";
        if (details.Contains("Standard security servicing ended on ", StringComparison.Ordinal))
            return "Standard security servicing ended on {0}. Upgrade to a supported Windows release.";
        if (details.Contains("Standard Windows 10 support ended on 14 October 2025.", StringComparison.Ordinal))
            return "Standard Windows 10 support ended on 14 October 2025. Without verified Extended Security Updates (ESU), this device no longer receives regular Microsoft security fixes.";
        if (details.Contains("Microsoft security updates for ", StringComparison.Ordinal) && details.Contains(" are scheduled through ", StringComparison.Ordinal))
            return "Microsoft security updates for this Windows Server release are scheduled through {0}.";
        if (details.Contains("Microsoft security updates for ", StringComparison.Ordinal) && details.Contains(" ended on ", StringComparison.Ordinal))
            return "Microsoft security updates for this Windows Server release ended on {0}.";
        if (details.Contains("not in the built-in lifecycle table", StringComparison.Ordinal))
            return "This Windows release is not in the built-in lifecycle table. Support status has not been verified.";
        if (details.Contains("LTSC has a separate lifecycle", StringComparison.Ordinal))
            return "LTSC has a separate lifecycle. Support has not been verified.";
        return details;
    }

    private static object[]? LifecycleArgs(string details)
    {
        string? date = DateAfter(details, "scheduled through ") ?? DateAfter(details, "ended on ");
        return date is null ? null : new object[] { date };
    }

    private static string? DateAfter(string details, string marker)
    {
        int start = details.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) return null;
        start += marker.Length;
        int end = details.IndexOf('.', start);
        if (end < 0) end = details.Length;
        string date = details[start..end].Trim();
        int paren = date.IndexOf(" (", StringComparison.Ordinal);
        if (paren > 0) date = date[..paren];
        return date.Length == 0 ? null : date;
    }

    private static IEnumerable<HealthCheckResult> AssessUpdates(HealthAssessmentInputs input, DateTime now)
    {
        var windows = HealthStatusAssessor.AssessWindowsUpdates(input.Legacy.PendingUpdates, input.Legacy.WindowsInventoryKnown);
        var windowsCheck = FromLegacy(windows, HealthCheckCategory.WindowsUpdates, 16, now, "Windows Update inventory");
        if (!input.Legacy.WindowsInventoryKnown)
        {
            windowsCheck = windowsCheck with
            {
                Status = HealthCheckStatus.NotChecked,
                RecommendationKey = "Search for Windows updates on the Updates page.",
                DescriptionKey = "Windows Update has not been checked. The PC is not marked as up to date."
            };
        }
        else if (input.WindowsSearchFailed)
        {
            windowsCheck = windowsCheck with
            {
                Status = HealthCheckStatus.NotAvailable,
                DescriptionKey = "The last Windows Update search failed. A previous result is not treated as current.",
                RecommendationKey = "Search for Windows updates on the Updates page."
            };
        }
        else if (input.LastWindowsSearch is DateTime searched && now - searched > TimeSpan.FromDays(7) && windows.Level == HealthStatusLevel.Good)
        {
            windowsCheck = windowsCheck with
            {
                Status = HealthCheckStatus.Warning,
                DescriptionKey = "The last successful Windows Update search is older than 7 days.",
                RecommendationKey = "Search for Windows updates on the Updates page."
            };
        }

        if (windows.Level == HealthStatusLevel.Critical)
            windowsCheck = windowsCheck with { ConfirmedCritical = true, Severity = HealthCheckSeverity.Critical };

        yield return windowsCheck;

        var apps = HealthStatusAssessor.AssessSoftwareUpdates(input.Legacy.ApplicationUpdateCount, input.Legacy.ApplicationInventoryKnown);
        yield return FromLegacy(apps, HealthCheckCategory.ApplicationUpdates, 10, now, "WinGet inventory");

        var drivers = HealthStatusAssessor.AssessDriverUpdates(input.Legacy.PendingUpdates, input.Legacy.WindowsInventoryKnown);
        yield return FromLegacy(drivers, HealthCheckCategory.DriversFirmware, 10, now, "Windows Update driver inventory");

        if (!input.CollectedExtended)
        {
            yield return Pending("upd-reboot", HealthCheckCategory.WindowsUpdates, "Pending reboot", 6, now);
            yield break;
        }

        var reboot = input.Features?.Reboot;
        bool? pending = reboot is null ? null
            : reboot.WindowsUpdate == true || reboot.Servicing == true || reboot.FileOperations == true ? true
            : reboot.WindowsUpdate is null && reboot.Servicing is null && reboot.FileOperations is null ? null
            : false;
        if (pending is null)
        {
            yield return Check("upd-reboot", HealthCheckCategory.WindowsUpdates, "Pending reboot", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "No pending restart",
                "Pending restart state could not be read.",
                "Restart Windows if an update asked for it, then run the health check again.",
                "RebootRequired registry keys", now, 6);
        }
        else if (pending == true)
        {
            yield return Check("upd-reboot", HealthCheckCategory.WindowsUpdates, "Pending reboot", HealthCheckStatus.Warning,
                HealthCheckSeverity.Medium, "Pending", "No pending restart",
                "Windows is waiting for a restart to finish updates.",
                "Restart the PC to finish pending updates.",
                "RebootRequired registry keys", now, 6);
        }
        else
        {
            yield return Check("upd-reboot", HealthCheckCategory.WindowsUpdates, "Pending reboot", HealthCheckStatus.Healthy,
                HealthCheckSeverity.None, "None", "No pending restart",
                "No pending restart was reported.",
                null, "RebootRequired registry keys", now, 6);
        }
    }

    private static IEnumerable<HealthCheckResult> AssessHardware(HealthAssessmentInputs input, DateTime now, bool isVirtual, bool norwegian)
    {
        var disks = HealthStatusAssessor.AssessDisks(input.Legacy.Drives);
        var diskCheck = FromLegacy(disks, HealthCheckCategory.Hardware, 12, now, "DriveHealthReader");
        if (disks.Level == HealthStatusLevel.Critical)
            diskCheck = diskCheck with { ConfirmedCritical = true, Severity = HealthCheckSeverity.Critical };
        if (isVirtual && disks.Level == HealthStatusLevel.Unknown)
        {
            diskCheck = diskCheck with
            {
                Status = HealthCheckStatus.Information,
                ScoreWeight = 0,
                Applicability = HealthCheckApplicability.VirtualMachineAdjusted,
                DescriptionKey = "Virtual disk status is reported when Windows provides it. Missing physical SMART data is not a hardware failure."
            };
        }
        yield return diskCheck;

        yield return AssessSystemDisk(input, now);
        yield return AssessBattery(input, now, isVirtual);
        foreach (var reading in AssessLiveReadings(input, now, isVirtual, norwegian))
            yield return reading;

        if (isVirtual)
        {
            yield return Check("hw-ssd-life", HealthCheckCategory.Hardware, "SSD remaining life", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "",
                "SSD remaining life is not available on a virtual machine.",
                null, "hypervisor", now, 0,
                applicability: HealthCheckApplicability.VirtualMachineAdjusted);
        }
    }

    private static IEnumerable<HealthCheckResult> AssessLiveReadings(HealthAssessmentInputs input, DateTime now, bool isVirtual, bool norwegian)
    {
        var hardware = input.Hardware;
        double? cpuTemp = isVirtual ? null : CpuCelsius(hardware);
        double? gpuTemp = isVirtual ? null : GpuCelsius(hardware);
        int? fanRpm = isVirtual ? null : LowestFanRpm(hardware);
        string fanText = FanText(hardware);

        yield return AssessTemperature("hw-cpu-temp", "CPU temperature", cpuTemp, fanRpm, isVirtual, now,
            isVirtual
                ? "Physical CPU temperature is not available on a virtual machine. This is not a hardware fault."
                : "CPU temperature was not reported by Windows. A missing temperature reading does not lower the score.");
        yield return AssessTemperature("hw-gpu-temp", "GPU temperature", gpuTemp, fanRpm, isVirtual, now,
            isVirtual
                ? "Physical GPU temperature is not available on a virtual machine. This is not a hardware fault."
                : "GPU temperature was not reported by Windows. A missing temperature reading does not lower the score.");

        if (fanRpm is int rpm)
        {
            yield return Check("hw-fan", HealthCheckCategory.Hardware, "Fan RPM", HealthCheckStatus.Information,
                HealthCheckSeverity.None, fanText, "",
                "Fan speed is {0}.",
                null, "Windows fan reading", now, 0) with { DescriptionArgs = new object[] { fanText } };
        }
        else
        {
            yield return Check("hw-fan", HealthCheckCategory.Hardware, "Fan RPM", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "",
                isVirtual
                    ? "Physical fan speed is not available on a virtual machine. This is not a hardware fault."
                    : "Fan speed was not reported by Windows. A missing fan reading does not lower the score.",
                null, isVirtual ? "hypervisor" : "Windows fan reading", now, 0,
                applicability: isVirtual ? HealthCheckApplicability.VirtualMachineAdjusted : HealthCheckApplicability.Applicable);
        }

        string? cpuText = hardware is null ? null : PcHardwareReader.FormatCpuUsage(hardware, norwegian);
        yield return AssessUsage("hw-cpu-usage", "CPU usage", hardware?.CpuUsagePercent, now,
            "CPU usage was not reported by Windows.", cpuText);
        double? memoryPercent = null;
        string? memoryText = hardware is null ? null : PcHardwareReader.FormatMemoryUsage(hardware, norwegian);
        long? memoryTotal = hardware?.MemoryInstalledBytes ?? hardware?.MemoryVisibleBytes;
        if (hardware?.MemoryUsedBytes is long used && memoryTotal is long total && total > 0 && used >= 0)
            memoryPercent = used * 100.0 / total;
        yield return AssessUsage("hw-memory-usage", "Memory usage", memoryPercent, now,
            "Memory usage was not reported by Windows.", memoryText);

        var drive = hardware is null ? null : SystemDrive(hardware);
        double? diskPercent = drive is { TotalBytes: > 0 }
            ? drive.UsedBytes * 100.0 / drive.TotalBytes
            : null;
        string? diskUsageText = hardware is null ? null : PcHardwareReader.FormatDiskUsage(hardware, norwegian);
        yield return AssessUsage("hw-disk-usage", "Disk usage", diskPercent, now,
            "Disk usage was not reported by Windows.", diskUsageText);

        string? spaceText = hardware is null ? null : PcHardwareReader.FormatDiskSpace(hardware, norwegian);
        if (!string.IsNullOrWhiteSpace(spaceText))
        {
            yield return Check("hw-disk-capacity", HealthCheckCategory.Hardware, "Disk space", HealthCheckStatus.Information,
                HealthCheckSeverity.None, spaceText, "",
                "Disk space available is {0}.",
                null, "DriveInfo", now, 0) with { DescriptionArgs = new object[] { spaceText } };
        }
        else
        {
            yield return Check("hw-disk-capacity", HealthCheckCategory.Hardware, "Disk space", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "",
                "Disk space was not reported by Windows.",
                null, "DriveInfo", now, 0);
        }
    }

    private static HealthCheckResult AssessTemperature(
        string id, string name, double? celsius, int? fanRpm, bool isVirtual, DateTime now, string missing)
    {
        if (celsius is not double value || value <= 0 || value >= 130)
        {
            return Check(id, HealthCheckCategory.Hardware, name, HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "", missing, null, isVirtual ? "hypervisor" : "thermal sensor", now, 0,
                applicability: isVirtual ? HealthCheckApplicability.VirtualMachineAdjusted : HealthCheckApplicability.Applicable);
        }

        string measured = value.ToString("0.#") + " °C";
        if (value >= HealthScorePolicy.TemperatureCriticalC || value >= HealthScorePolicy.TemperatureWarningC)
        {
            bool critical = value >= HealthScorePolicy.TemperatureCriticalC;
            string recommendation = fanRpm is int rpm && rpm <= HealthScorePolicy.FanLowRpm
                ? "Temperature is high and fan speed is low or zero. Check cooling."
                : fanRpm is null
                    ? "Temperature is high and cooling could not be confirmed."
                    : "Check cooling and airflow. A confirmed high temperature reduces the score.";
            return Check(id, HealthCheckCategory.Hardware, name,
                critical ? HealthCheckStatus.Critical : HealthCheckStatus.Warning,
                critical ? HealthCheckSeverity.High : HealthCheckSeverity.Medium,
                measured, "< " + HealthScorePolicy.TemperatureWarningC.ToString("0") + " °C",
                "Temperature is {0}.",
                recommendation, "thermal sensor", now, critical ? 8 : 6,
                confirmed: critical) with { DescriptionArgs = new object[] { measured } };
        }

        return Check(id, HealthCheckCategory.Hardware, name, HealthCheckStatus.Information,
            HealthCheckSeverity.None, measured, "",
            "Temperature is {0}. A normal reading is informational and is not classified as a hardware failure.",
            null, "thermal sensor", now, 0) with { DescriptionArgs = new object[] { measured } };
    }

    private static HealthCheckResult AssessUsage(
        string id, string name, double? percent, DateTime now, string missing, string? measuredOverride = null)
    {
        if (percent is not double value || value < 0 || value > 100)
        {
            return Check(id, HealthCheckCategory.Hardware, name, HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "", missing, null, "Windows", now, 0);
        }

        string measured = string.IsNullOrWhiteSpace(measuredOverride) ? value.ToString("0") + " %" : measuredOverride;
        // Samples inside one refresh are not sustained. Warning only if a later refresh is still high.
        bool sustained = UsageRefreshHistory.IsHigh(value) && UsageRefreshHistory.WasHighOnEarlierRefresh(id, now);
        if (sustained)
        {
            return Check(id, HealthCheckCategory.Hardware, name, HealthCheckStatus.Warning,
                HealthCheckSeverity.Medium, measured, "",
                "Usage is {0}. Sustained high usage is a warning, not a hardware failure.",
                "Close unused programs if this usage continues.", "Windows", now, 2) with
            { DescriptionArgs = new object[] { measured } };
        }

        return Check(id, HealthCheckCategory.Hardware, name, HealthCheckStatus.Information,
            HealthCheckSeverity.None, measured, "",
            "Usage is {0}. A single reading is not a hardware failure.",
            null, "Windows", now, 0) with { DescriptionArgs = new object[] { measured } };
    }

    private static void RememberUsageRefresh(HealthAssessmentInputs input, DateTime now)
    {
        var hardware = input.Hardware;
        if (hardware is null) return;
        double? memory = null;
        long? total = hardware?.MemoryInstalledBytes ?? hardware?.MemoryVisibleBytes;
        if (hardware?.MemoryUsedBytes is long used && total is long of && of > 0 && used >= 0)
            memory = used * 100.0 / of;
        var drive = hardware is null ? null : SystemDrive(hardware);
        double? disk = drive is { TotalBytes: > 0 } ? drive.UsedBytes * 100.0 / drive.TotalBytes : null;
        UsageRefreshHistory.Remember(now, hardware?.CpuUsagePercent, memory, disk);
    }

    private static double? CpuCelsius(PcHardwareReader.Snapshot? hardware)
    {
        var zones = hardware?.ThermalZones.Where(z => PcHardwareReader.IsPlausibleTemperature(z.Celsius)).ToList();
        return zones is { Count: > 0 } ? PcHardwareReader.PickCpuZone(zones)?.Celsius : null;
    }

    private static double? GpuCelsius(PcHardwareReader.Snapshot? hardware) =>
        hardware?.GpuAdapters
            .Where(a => a.Celsius is double c && PcHardwareReader.IsPlausibleTemperature(c))
            .Select(a => a.Celsius)
            .OrderByDescending(c => c)
            .FirstOrDefault();

    private static int? LowestFanRpm(PcHardwareReader.Snapshot? hardware)
    {
        var fans = hardware?.Fans.Where(f => f.Rpm >= 0).ToList();
        return fans is { Count: > 0 } ? fans.Min(f => f.Rpm) : null;
    }

    private static string FanText(PcHardwareReader.Snapshot? hardware)
    {
        var fans = hardware?.Fans.Where(f => f.Rpm >= 0).ToList() ?? new List<PcHardwareReader.FanReading>();
        return fans.Count == 0
            ? ""
            : string.Join(" · ", fans.Select(f => (string.IsNullOrWhiteSpace(f.Name) ? "Fan" : f.Name) + " " + f.Rpm + " RPM"));
    }

    private static PcHardwareReader.DriveUse? SystemDrive(PcHardwareReader.Snapshot hardware) =>
        hardware.Drives.FirstOrDefault(d => d.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase))
        ?? hardware.Drives.FirstOrDefault();

    /// <summary>
    /// Low disk space is mentioned as a possible reason only when Windows also reports updates
    /// that are pending or not installed. An unchecked inventory is not treated as that fact.
    /// </summary>
    private static bool UpdatesMayBeBlockedByDisk(HealthAssessmentInputs input)
    {
        if (!input.Legacy.WindowsInventoryKnown) return false;
        var windows = HealthStatusAssessor.AssessWindowsUpdates(input.Legacy.PendingUpdates, inventoryKnown: true);
        return windows.Level is HealthStatusLevel.Warning or HealthStatusLevel.Critical;
    }

    private static HealthCheckResult AssessSystemDisk(HealthAssessmentInputs input, DateTime now)
    {
        var spaces = input.DiskSpace;
        if (spaces is null || spaces.Count == 0)
        {
            if (!input.CollectedExtended)
                return Pending("hw-disk-space", HealthCheckCategory.Hardware, "System disk space", 8, now);
            return Check("hw-disk-space", HealthCheckCategory.Hardware, "System disk space", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "> 20% free",
                "System disk free space could not be read.",
                "Open Harddrive status and check free space.",
                "DriveInfo", now, 8);
        }

        var system = spaces.FirstOrDefault(d => d.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase)) ?? spaces[0];
        double freePercent = system.TotalBytes <= 0 ? 0 : system.FreeBytes * 100.0 / system.TotalBytes;
        string measured = freePercent.ToString("0.#") + " % free";
        string recommendation = UpdatesMayBeBlockedByDisk(input)
            ? "Low disk space can be why updates are not installed. Free space on the system disk, then install the pending updates."
            : "";
        if (freePercent < HealthScorePolicy.SystemDiskWarningFreePercent)
        {
            return Check("hw-disk-space", HealthCheckCategory.Hardware, "System disk space", HealthCheckStatus.Critical,
                HealthCheckSeverity.High, measured, "> 20% free",
                "The system disk has less than 10% free space.",
                recommendation.Length > 0 ? recommendation : "Free space on the system disk. Move or delete unused files.",
                "DriveInfo", now, 8);
        }

        if (freePercent <= HealthScorePolicy.SystemDiskHealthyFreePercent
            || system.FreeBytes < HealthScorePolicy.SystemDiskWarningFreeBytes)
        {
            return Check("hw-disk-space", HealthCheckCategory.Hardware, "System disk space", HealthCheckStatus.Warning,
                HealthCheckSeverity.Medium, measured, "> 20% free",
                "The system disk is getting full.",
                recommendation.Length > 0 ? recommendation : "Free space on the system disk before updates or applications fail.",
                "DriveInfo", now, 8);
        }

        return Check("hw-disk-space", HealthCheckCategory.Hardware, "System disk space", HealthCheckStatus.Healthy,
            HealthCheckSeverity.None, measured, "> 20% free",
            "The system disk has sufficient free space.",
            null, "DriveInfo", now, 8);
    }

    private static HealthCheckResult AssessBattery(HealthAssessmentInputs input, DateTime now, bool isVirtual)
    {
        if (isVirtual)
        {
            return Check("hw-battery", HealthCheckCategory.Hardware, "Battery", HealthCheckStatus.NotApplicable,
                HealthCheckSeverity.None, "", "",
                "Battery health is not relevant on a virtual machine.",
                null, "hypervisor", now, 0,
                applicability: HealthCheckApplicability.NotApplicable);
        }

        if (!input.CollectedExtended)
            return Pending("hw-battery", HealthCheckCategory.Hardware, "Battery", 4, now);

        var battery = input.Battery;
        if (battery is null || battery.Error is not null && !battery.Present)
        {
            return Check("hw-battery", HealthCheckCategory.Hardware, "Battery", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "",
                "Battery information could not be read.",
                null, "Win32_Battery", now, 4, error: battery?.Error);
        }

        if (!battery.Present)
        {
            return Check("hw-battery", HealthCheckCategory.Hardware, "Battery", HealthCheckStatus.NotApplicable,
                HealthCheckSeverity.None, "", "",
                "This PC has no battery.",
                null, "Win32_Battery", now, 0,
                applicability: HealthCheckApplicability.NotApplicable);
        }

        double? health = null;
        if (battery.DesignCapacity is int design && design > 0 && battery.FullChargeCapacity is int full)
            health = full * 100.0 / design;

        if (health is null)
        {
            return Check("hw-battery", HealthCheckCategory.Hardware, "Battery", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, battery.CurrentChargePercent is int charge ? charge + " %" : "",
                "Full charge / design capacity",
                "Battery design or full-charge capacity was not reported. Health is not estimated.",
                null, "Win32_Battery / BatteryFullChargedCapacity", now, 4);
        }

        var status = health >= 80 ? HealthCheckStatus.Healthy
            : health >= 50 ? HealthCheckStatus.Warning
            : HealthCheckStatus.Critical;
        return Check("hw-battery", HealthCheckCategory.Hardware, "Battery", status,
            status == HealthCheckStatus.Healthy ? HealthCheckSeverity.None : HealthCheckSeverity.Medium,
            health.Value.ToString("0.#") + " %", "≥ 80 %",
            "Battery health is full-charge capacity divided by design capacity.",
            status == HealthCheckStatus.Healthy ? null : "Plan a battery replacement if runtime is no longer sufficient.",
            "Win32_Battery / BatteryFullChargedCapacity", now, 4);
    }

    private static HealthCheckResult AssessConnectivity(HealthAssessmentInputs input, DateTime now)
    {
        var item = HealthStatusAssessor.AssessInternet(input.Legacy.InternetOk, input.Legacy.InternetDetail);
        if (IsPlaceholder(item.DetailKey) && input.Legacy.InternetOk == true)
            item = item with { DetailKey = "The PC reached the internet over TCP 443." };
        return FromLegacy(item, HealthCheckCategory.Internet, 0, now, "TCP 443 probe") with
        {
            Status = item.Level == HealthStatusLevel.Unknown ? HealthCheckStatus.NotChecked
                : item.Level == HealthStatusLevel.Good ? HealthCheckStatus.Information
                : HealthCheckStatus.Warning,
            ScoreWeight = 0
        };
    }

    private static HealthCheckResult AssessSecureBoot(HealthSecurityFeatureReading? features, DateTime now, bool isVirtual)
    {
        if (features is null || !features.SecureBootReadable)
        {
            return Check("sec-secure-boot", HealthCheckCategory.Security, "Secure Boot", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "On",
                "Secure Boot state could not be read.",
                "Review Secure Boot in UEFI if the organisation requires it.",
                "SecureBoot registry", now, 4);
        }

        if (features.SecureBoot is null)
        {
            return Check("sec-secure-boot", HealthCheckCategory.Security, "Secure Boot",
                isVirtual ? HealthCheckStatus.NotAvailable : HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "On",
                "Secure Boot is not supported or not reported on this firmware.",
                null, "SecureBoot registry", now, 4);
        }

        return features.SecureBoot == true
            ? Check("sec-secure-boot", HealthCheckCategory.Security, "Secure Boot", HealthCheckStatus.Healthy,
                HealthCheckSeverity.None, "On", "On", "Secure Boot is enabled.", null, "SecureBoot registry", now, 4)
            : Check("sec-secure-boot", HealthCheckCategory.Security, "Secure Boot", HealthCheckStatus.Warning,
                HealthCheckSeverity.Medium, "Off", "On",
                "Secure Boot is disabled. This is not classified as critical by itself.",
                "Enable Secure Boot in UEFI if the hardware and organisation policy allow it.",
                "SecureBoot registry", now, 4);
    }

    private static HealthCheckResult AssessTpm(HealthSecurityFeatureReading? features, DateTime now, bool isVirtual)
    {
        if (features?.TpmVersion is null)
        {
            return Check("sec-tpm", HealthCheckCategory.Security, "TPM", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "TPM 2.0",
                isVirtual ? "Virtual TPM status could not be read." : "TPM status could not be read.",
                null, "Windows11Eligibility TPM", now, 4);
        }

        if (features.TpmVersion >= 2)
            return Check("sec-tpm", HealthCheckCategory.Security, "TPM", HealthCheckStatus.Healthy,
                HealthCheckSeverity.None, "TPM 2.0", "TPM 2.0", "TPM 2.0 is present.", null, "Windows11Eligibility TPM", now, 4);
        if (features.TpmVersion == 1)
            return Check("sec-tpm", HealthCheckCategory.Security, "TPM", HealthCheckStatus.Warning,
                HealthCheckSeverity.Medium, "TPM 1.2", "TPM 2.0", "TPM 1.2 is present. TPM 2.0 is recommended.",
                "Review TPM requirements for this Windows release.", "Windows11Eligibility TPM", now, 4);
        return Check("sec-tpm", HealthCheckCategory.Security, "TPM", HealthCheckStatus.Warning,
            HealthCheckSeverity.Medium, "Not present", "TPM 2.0", "No TPM was reported.",
            "Review TPM availability if BitLocker or Windows 11 is required.", "Windows11Eligibility TPM", now, 4);
    }

    private static HealthCheckResult AssessBitLocker(HealthSecurityFeatureReading? features, DateTime now)
    {
        string status = features?.BitLockerStatus ?? "Not available";
        if (status is "Not available" or "")
        {
            return Check("sec-bitlocker", HealthCheckCategory.Security, "BitLocker", HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", "System disk protected",
                "BitLocker or device encryption status could not be read. Administrator rights are often required.",
                "Review BitLocker in Windows Security.",
                "Win32_EncryptableVolume", now, 3);
        }

        return status == "On"
            ? Check("sec-bitlocker", HealthCheckCategory.Security, "BitLocker", HealthCheckStatus.Healthy,
                HealthCheckSeverity.None, "On", "On", "The system disk reports encryption protection on.",
                null, "Win32_EncryptableVolume", now, 3)
            : Check("sec-bitlocker", HealthCheckCategory.Security, "BitLocker", HealthCheckStatus.Warning,
                HealthCheckSeverity.Medium, "Off", "On",
                "System disk encryption is off. This optional protection is not classified as critical.",
                "Consider enabling BitLocker or device encryption.",
                "Win32_EncryptableVolume", now, 3);
    }

    private static HealthCheckResult Flag(
        string id, string name, bool? value, bool expectedOn, bool optional, double weight, DateTime now,
        string source, string healthy, string problem, string recommendation)
    {
        if (value is null)
            return Check(id, HealthCheckCategory.Security, name, HealthCheckStatus.NotAvailable,
                HealthCheckSeverity.None, "", expectedOn ? "On" : "Off",
                UnreadStatus(name), recommendation, source, now, weight);

        bool ok = expectedOn ? value == true : value == false;
        if (ok)
            return Check(id, HealthCheckCategory.Security, name, HealthCheckStatus.Healthy,
                HealthCheckSeverity.None, "On", "On", healthy, null, source, now, weight);

        return Check(id, HealthCheckCategory.Security, name,
            optional ? HealthCheckStatus.Warning : HealthCheckStatus.Warning,
            HealthCheckSeverity.Medium, "Off", "On", problem, recommendation, source, now, weight);
    }

    private static HealthCheckResult ServiceCheck(
        string id, HealthCheckCategory category, string name, string? state, double weight, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(state) || state == "Not available")
            return Check(id, category, name, HealthCheckStatus.NotAvailable, HealthCheckSeverity.None, "", "Running",
                UnreadService(name), null, "ServiceController", now, weight);
        if (state.Equals("Running", StringComparison.OrdinalIgnoreCase))
            return Check(id, category, name, HealthCheckStatus.Healthy, HealthCheckSeverity.None, state, "Running",
                RunningService(name), null, "ServiceController", now, weight);
        return Check(id, category, name, HealthCheckStatus.Warning, HealthCheckSeverity.Medium, state, "Running",
            StoppedService(name), ReviewService(name), "ServiceController", now, weight);
    }

    private static HealthMachineIdentity BuildIdentity(HealthAssessmentInputs input, VirtualMachineInfo vm)
    {
        var machine = input.Machine;
        bool? virt = vm.IsVirtual;
        return new(
            Blank(input.Legacy.DeviceName),
            Blank(machine?.Manufacturer),
            Blank(machine?.Model),
            Blank(machine?.Product),
            Blank(machine?.Serial),
            Blank(input.Legacy.OsSupport.Name),
            Blank(input.Legacy.PcInfo?.WindowsBuild),
            Environment.Is64BitOperatingSystem ? "x64" : "x86",
            virt == true,
            vm.Platform,
            virt == true ? "Virtual machine" : virt == false ? "Physical computer" : "Device type unknown",
            Blank(input.Legacy.LocalIp),
            input.Legacy.WanIp,
            input.Network?.Isp,
            MachineTag.Display(input.Legacy.MachineTag));
    }

    private static HealthHardwareSnapshot? BuildHardware(HealthAssessmentInputs input, bool isVirtual)
    {
        var hw = input.Hardware;
        var spaces = input.DiskSpace ?? Array.Empty<HealthDiskSpaceReading>();
        var storage = new List<HealthStorageDevice>();
        foreach (var drive in input.Legacy.Drives)
        {
            var space = spaces.FirstOrDefault(s => VolumeBelongsToDisk(drive.DriveLetters, s.Name));
            long total = drive.SizeBytes > 0 ? drive.SizeBytes : space?.TotalBytes ?? 0;
            long? free = space?.FreeBytes;
            long? used = free is long f && total > 0 ? total - f : null;
            double? freePct = free is long fr && total > 0 ? fr * 100.0 / total : null;
            storage.Add(new(
                drive.DisplayName,
                "",
                drive.Model,
                string.IsNullOrWhiteSpace(drive.MediaType) ? drive.BusType : drive.MediaType,
                total,
                used,
                free,
                freePct,
                drive.HealthStatus,
                drive.OperationalStatus,
                drive.SmartStatusAvailable
                    ? (drive.PredictFailure == true ? "Failure predicted" : "No failure predicted")
                    : "Not available",
                isVirtual ? null : drive.TemperatureC,
                isVirtual ? null : drive.HealthPercent,
                drive.PowerOnHours,
                drive.ReadErrors,
                isVirtual,
                drive.DriveLetters.Contains("C", StringComparison.OrdinalIgnoreCase),
                drive.BusType));
        }

        if (storage.Count == 0)
        {
            foreach (var space in spaces)
            {
                storage.Add(new(space.Name, "", space.Name, "", space.TotalBytes, space.TotalBytes - space.FreeBytes,
                    space.FreeBytes, space.TotalBytes > 0 ? space.FreeBytes * 100.0 / space.TotalBytes : null,
                    "", "", "Not available", null, null, null, null, isVirtual,
                    space.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase)));
            }
        }
        // Capacity stays unavailable unless a fixed volume on that disk was read.
        // A secondary disk must not inherit the system volume's free space.

        HealthBatteryInfo? battery = null;
        if (input.Battery is { } b)
        {
            double? health = b.DesignCapacity is int d && d > 0 && b.FullChargeCapacity is int f ? f * 100.0 / d : null;
            battery = new(b.Present, b.DesignCapacity, b.FullChargeCapacity, b.CurrentChargePercent, b.CycleCount, health);
        }

        if (hw is null && storage.Count == 0 && battery is null && input.Uptime is null)
            return null;

        long? totalMem = hw?.MemoryInstalledBytes ?? hw?.MemoryVisibleBytes;
        long? usedMem = hw?.MemoryUsedBytes;
        long? avail = totalMem is long t && usedMem is long u ? Math.Max(0, t - u) : null;
        string bios = hw?.Firmware.FirstOrDefault(f => f.Kind == "bios")?.Version ?? "";
        string biosDate = hw?.Firmware.FirstOrDefault(f => f.Kind == "bios")?.Detail ?? "";

        bool norwegian = input.Language == "no";
        string memoryUsage = hw is null ? "" : PcHardwareReader.FormatMemoryUsage(hw, norwegian) ?? "";
        string diskUsage = hw is null ? "" : PcHardwareReader.FormatDiskUsage(hw, norwegian) ?? "";
        string diskSpace = hw is null ? "" : PcHardwareReader.FormatDiskSpace(hw, norwegian) ?? "";

        return new(
            hw?.ProcessorName ?? "",
            null,
            hw is null ? null : Environment.ProcessorCount,
            hw?.CpuUsagePercent,
            isVirtual ? null : CpuCelsius(hw),
            totalMem,
            usedMem,
            avail,
            storage,
            battery,
            bios,
            biosDate,
            input.Uptime,
            input.LastBoot,
            isVirtual ? null : GpuCelsius(hw),
            isVirtual ? "" : FanText(hw),
            memoryUsage,
            diskUsage,
            diskSpace);
    }

    private static HealthSecuritySnapshot? BuildSecurity(HealthAssessmentInputs input)
    {
        if (!input.CollectedExtended && input.Antivirus is null && input.Features is null)
            return null;

        var defender = input.Antivirus?.Defender;
        var products = input.Antivirus?.Products;
        var legacy = input.Legacy.Defender;
        string product = products is { Count: > 0 }
            ? string.Join(", ", products.Select(p => p.Name))
            : defender is not null ? "Microsoft Defender Antivirus"
            : legacy is not null ? "Microsoft Defender Antivirus" : "";
        var features = input.Features;
        bool? pending = features?.Reboot is { } r
            ? r.WindowsUpdate == true || r.Servicing == true || r.FileOperations == true
            : null;

        return new(
            product,
            defender?.RunningMode ?? legacy?.Label ?? "",
            defender?.RealTimeProtectionEnabled ?? (legacy?.Level == "green" ? true : legacy?.Level == "red" ? false : null),
            defender?.SignatureVersion ?? legacy?.SignatureVersion ?? "",
            defender?.SignaturesUpdated ?? legacy?.SignatureLastUpdated,
            DateTime.Now,
            defender?.RunningMode ?? legacy?.Label ?? "",
            defender?.TamperProtected,
            defender?.CloudProtection,
            defender?.LastQuickScan,
            defender?.LastFullScan,
            input.Firewall?.Effective ?? input.Legacy.FirewallProfiles,
            input.Firewall?.InUse is { Count: > 0 } used ? string.Join(", ", used) : "",
            input.Firewall?.OtherProducts is { Count: > 0 } fw ? string.Join(", ", fw) : "Windows Firewall",
            features?.SecureBoot,
            features?.TpmVersion is int tpm ? "TPM " + tpm + ".0" : "",
            features?.TpmStatus ?? "",
            features?.BitLockerStatus ?? "",
            features?.SmartScreen,
            features?.Uac,
            features?.MemoryIntegrity,
            features?.Vbs,
            features?.CredentialGuard,
            features?.WindowsUpdateService ?? "",
            features?.SecurityCenterService ?? "",
            pending,
            input.Legacy.OsSupport.Name,
            input.Legacy.OsSupport.Version,
            input.Legacy.OsSupport.Status,
            "",
            "ESU enrollment cannot be verified by this indicator.",
            features?.InsiderStatus ?? "");
    }

    private static IReadOnlyList<string> Limitations(HealthAssessmentInputs input, bool isVirtual)
    {
        var list = new List<string>
        {
            "Cloud-delivered protection, last quick scan, and last full scan are reported only when Windows provides them.",
            "Third-party antivirus health is taken from Windows Security Center and is not assumed current from registration alone.",
            "Detailed NVMe SMART attribute tables are not exposed to this app; Windows health status is used instead.",
            "Expected ISP speed is not available without a new external service."
        };
        if (isVirtual)
            list.Add("Physical temperature and SSD remaining life are not applicable on a virtual machine.");
        if (input.Features?.BitLockerStatus == "Not available")
            list.Add("BitLocker status often requires administrator rights.");
        return list;
    }

    private static HealthCheckResult FromLegacy(
        HealthStatusItem item,
        HealthCheckCategory category,
        double weight,
        DateTime now,
        string source)
    {
        var status = item.Level switch
        {
            HealthStatusLevel.Good => HealthCheckStatus.Healthy,
            HealthStatusLevel.Warning => HealthCheckStatus.Warning,
            HealthStatusLevel.Critical => HealthCheckStatus.Critical,
            _ when item.StatusKey is "Not checked" => HealthCheckStatus.NotChecked,
            _ => HealthCheckStatus.NotAvailable
        };
        return new HealthCheckResult
        {
            Id = item.Id,
            Category = category,
            DisplayNameKey = item.TitleKey,
            Status = status,
            Severity = status == HealthCheckStatus.Critical ? HealthCheckSeverity.High : HealthCheckSeverity.None,
            MeasuredValue = item.StatusKey,
            DescriptionKey = item.DetailKey,
            DescriptionArgs = item.DetailArgs,
            RecommendationKey = item.RecommendationKey,
            RecommendationArgs = item.RecommendationArgs,
            DataSource = source,
            LastChecked = now,
            ScoreWeight = weight,
            ConfirmedCritical = false
        };
    }

    private static string UnreadStatus(string name) => name switch
    {
        "UAC" => "UAC status could not be read.",
        "SmartScreen" => "SmartScreen status could not be read.",
        "Memory Integrity" => "Memory Integrity status could not be read.",
        "Virtualization-based security" => "Virtualization-based security status could not be read.",
        "Credential Guard" => "Credential Guard status could not be read.",
        _ => name + " status could not be read."
    };

    private static string UnreadService(string name) => name switch
    {
        "Windows Update Service" => "Windows Update Service state could not be read.",
        "Windows Security Center Service" => "Windows Security Center Service state could not be read.",
        _ => name + " state could not be read."
    };

    private static string RunningService(string name) => name switch
    {
        "Windows Update Service" => "Windows Update Service is running.",
        "Windows Security Center Service" => "Windows Security Center Service is running.",
        _ => name + " is running."
    };

    private static string StoppedService(string name) => name switch
    {
        "Windows Update Service" => "Windows Update Service is not running.",
        "Windows Security Center Service" => "Windows Security Center Service is not running.",
        _ => name + " is not running."
    };

    private static string ReviewService(string name) => name switch
    {
        "Windows Update Service" => "Review the Windows Update Service in Windows.",
        "Windows Security Center Service" => "Review the Windows Security Center Service in Windows.",
        _ => "Review the " + name + " in Windows."
    };

    private static string NotCollected(string name) => name switch
    {
        "Secure Boot" => "Secure Boot was not collected in this check.",
        "TPM" => "TPM was not collected in this check.",
        "BitLocker" => "BitLocker was not collected in this check.",
        "UAC" => "UAC was not collected in this check.",
        "Pending reboot" => "Pending reboot was not collected in this check.",
        "System disk space" => "System disk space was not collected in this check.",
        "Battery" => "Battery was not collected in this check.",
        _ => name + " was not collected in this check."
    };

    private static HealthCheckResult Pending(string id, HealthCheckCategory category, string name, double weight, DateTime now) =>
        Check(id, category, name, HealthCheckStatus.NotChecked, HealthCheckSeverity.None, "", "",
            NotCollected(name),
            "Run the health check again to collect this item.",
            "not collected", now, weight);

    private static HealthCheckResult Check(
        string id,
        HealthCheckCategory category,
        string name,
        HealthCheckStatus status,
        HealthCheckSeverity severity,
        string measured,
        string expected,
        string description,
        string? recommendation,
        string source,
        DateTime now,
        double weight,
        bool confirmed = false,
        string? error = null,
        HealthCheckApplicability applicability = HealthCheckApplicability.Applicable) =>
        new()
        {
            Id = id,
            Category = category,
            DisplayNameKey = name,
            Status = status,
            Severity = severity,
            MeasuredValue = measured,
            ExpectedValue = expected,
            DescriptionKey = description,
            RecommendationKey = recommendation,
            DataSource = source,
            LastChecked = now,
            ScoreWeight = status is HealthCheckStatus.NotApplicable or HealthCheckStatus.Information ? 0 : weight,
            Applicability = applicability,
            ConfirmedCritical = confirmed,
            ErrorInformation = error
        };

    internal static bool VolumeBelongsToDisk(string driveLetters, string volumeName)
    {
        if (string.IsNullOrWhiteSpace(driveLetters) || string.IsNullOrWhiteSpace(volumeName))
            return false;
        string volume = volumeName.Trim().TrimEnd('\\', ':');
        if (volume.Length == 0) return false;
        foreach (var part in driveLetters.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string letter = part.Trim().TrimEnd('\\', ':');
            if (letter.Equals(volume, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsPlaceholder(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Equals("ok", StringComparison.OrdinalIgnoreCase);

    private static string Blank(string? value) =>
        string.IsNullOrWhiteSpace(value) || value == "—" ? "—" : value.Trim();

    private static string SafeVersion()
    {
        try { return UpdateExpress.ProductVersion.Display; }
        catch { return ""; }
    }
}
