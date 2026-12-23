using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using UpdateExpress.Models;
using UpdateExpress.Services.OemDrivers;

namespace UpdateExpress.Services;

/// <summary>
/// Facts about this PC used to decide whether an update may be shown or installed.
/// Applicability is separate from package signature and package integrity.
/// </summary>
internal sealed class CompatibilityContext
{
    public string Manufacturer { get; init; } = "";
    public string Model { get; init; } = "";
    public string Product { get; init; } = "";
    public string MachineType { get; init; } = "";
    public string BiosVersion { get; init; } = "";
    public string BiosFamily { get; init; } = "";
    public string OperatingSystem { get; init; } = "";
    public string Architecture { get; init; } = "";
    /// <summary>True only after a present-device inventory was read. Empty lists then mean the PC has no matching device.</summary>
    public bool InventoryLoaded { get; init; }
    public IReadOnlyList<string> DeviceNames { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> HardwareIds { get; init; } = Array.Empty<string>();
}

internal sealed class CompatibilityDecision
{
    public bool Accepted { get; init; }
    public bool Visible { get; init; }
    public bool InstallPermitted { get; init; }
    public bool ShowVerification { get; init; }
    public string Result { get; init; } = "";
    public string Reason { get; init; } = "";
    public string RequiredBiosFamily { get; init; } = "";
    public string RequiredMachineType { get; init; } = "";
    public string RequiredHardwareId { get; init; } = "";
    public string Source { get; init; } = "";
    public IReadOnlyList<string> Checks { get; init; } = Array.Empty<string>();
}

internal sealed class CompatibilityFilterResult
{
    public List<UpdateEntry> Updates { get; init; } = new();
    public int Discovered { get; init; }
    public int Validated { get; init; }
    public int Rejected { get; init; }
}

internal readonly record struct AppFilterResult(List<AppUpdate> Updates, int Discovered, int Validated, int Rejected);

/// <summary>
/// Decides which discovered updates are applicable to this PC.
/// Rejected updates stay out of the visible lists. Installation uses the same decision.
/// </summary>
internal static class UpdateCompatibility
{
    internal const string CheckManufacturer = "manufacturer";
    internal const string CheckMachineType = "machineType";
    internal const string CheckProduct = "product";
    internal const string CheckHardwareId = "hardwareId";
    internal const string CheckBiosFamily = "biosFamily";
    internal const string CheckWindows = "windows";
    internal const string CheckArchitecture = "architecture";
    internal const string CheckVersion = "version";
    internal const string CheckSignature = "signature";
    internal const string CheckIntegrity = "integrity";

    internal const string BiosFamilyMismatch = "BIOS family and machine type mismatch.";
    internal const string FirmwareMetadata = "Firmware update with insufficient compatibility metadata.";
    internal const string OtherMachineType = "OEM update intended for another machine type.";
    internal const string HardwareAbsent = "Driver for hardware that is not present.";
    internal const string HardwareRevision = "Driver intended for another hardware revision.";
    internal const string AppNotInstalled = "Software update for an application that is not installed.";
    internal const string OtherOperatingSystem = "Update intended for another operating system.";
    internal const string OtherArchitecture = "Update intended for another architecture.";
    internal const string ApplicabilityFailed = "Update failed mandatory applicability checks.";

    private static readonly Regex LenovoCode = new(
        @"\b(?<prefix>[A-Z][A-Z0-9]*?[A-Z])(?<rev>\d{2,3})(?<letter>[A-Z])\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex OtherWindows = new(
        @"\bWindows\s+(XP|Vista|7|8\.1|8)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "DRIVER", "DRIVERS", "WINDOWS", "WINDOW", "LENOVO", "DELL", "HEWLETT", "PACKARD",
        "THINKCENTRE", "THINKCENTER", "THINKPAD", "UPDATE", "UPDATES", "FOR", "BIT", "WITH",
        "AND", "THE", "SYSTEM", "SOFTWARE", "PACKAGE", "VERSION", "FIRMWARE", "BIOS", "UEFI",
        "FLASH", "NOTEBOOK", "DESKTOP", "INTEL", "REALTEK", "MEDIATEK", "AMD", "NVIDIA",
        "QUALCOMM", "AUDIO", "VIDEO", "WLAN", "WIFI", "BLUETOOTH", "CHIPSET", "CONTROLLER",
        "DEVICE", "DEVICES", "PCI", "USB", "HID", "CORP", "CORPORATION", "INC", "LTD",
        "MICROSOFT", "GRAPHICS", "NETWORK", "ADAPTER", "ETHERNET", "WIRELESS"
    };

    private static CompatibilityContext? _current;
    private static DateTimeOffset _currentAt;

    internal static int LastDiscovered { get; private set; }
    internal static int LastValidated { get; private set; }
    internal static int LastRejected { get; private set; }
    internal static int TotalDiscovered { get; private set; }
    internal static int TotalValidated { get; private set; }
    internal static int TotalRejected { get; private set; }
    /// <summary>True after this PC's hardware and OS context has been read for compatibility checks.</summary>
    internal static bool HardwareContextReady { get; private set; }

    internal static CompatibilityContext Current()
    {
        var now = DateTimeOffset.UtcNow;
        if (_current is not null && now - _currentAt < TimeSpan.FromMinutes(10))
            return _current;
        _current = Detect();
        _currentAt = now;
        return _current;
    }

    internal static CompatibilityContext Detect()
    {
        try
        {
            var identity = MachineIdentityReader.ReadFast();
            string bios = ReadBiosVersion();
            string family = ExtractBiosFamily(bios);
            var inventory = TryReadInventory();
            HardwareContextReady = true;
            return new CompatibilityContext
            {
                Manufacturer = identity.Manufacturer ?? "",
                Model = identity.Model ?? "",
                Product = identity.Product ?? "",
                MachineType = LenovoOemDriverCatalog.ResolveMachineType(identity.Product ?? "", identity.Model ?? ""),
                BiosVersion = bios,
                BiosFamily = family,
                OperatingSystem = CurrentOs(),
                Architecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
                InventoryLoaded = inventory.Loaded,
                DeviceNames = inventory.Names,
                HardwareIds = inventory.Ids
            };
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Compatibility context unavailable: " + ex.Message);
            HardwareContextReady = false;
            return new CompatibilityContext
            {
                OperatingSystem = CurrentOs(),
                Architecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString()
            };
        }
    }

    internal static string ExtractBiosFamily(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        foreach (Match match in LenovoCode.Matches(text))
        {
            string prefix = match.Groups["prefix"].Value;
            if (prefix.Length >= 4) return prefix.ToUpperInvariant();
        }
        return "";
    }

    internal static CompatibilityDecision Evaluate(UpdateEntry entry, CompatibilityContext context)
    {
        string title = entry.Title ?? "";
        if (MentionsOtherOperatingSystem(title))
            return Reject(entry, OtherOperatingSystem);
        if (MentionsOtherArchitecture(title, context))
            return Reject(entry, OtherArchitecture);
        if (IsFirmware(entry))
            return EvaluateFirmware(entry, context);
        if (IsApplication(entry))
            return EvaluateApplicationEntry(entry, context);
        if (IsOemDriver(entry))
            return EvaluateOemDriver(entry, context);
        if (IsDriver(entry))
            return EvaluateWindowsDriver(entry, context);
        if (IsWindowsSoftware(entry))
            return EvaluateWindowsSoftware(entry, context);
        return Reject(entry, ApplicabilityFailed);
    }

    internal static CompatibilityDecision EvaluateApp(AppUpdate app, CompatibilityContext context)
    {
        if (MentionsOtherOperatingSystem(app.DisplayName) || MentionsOtherOperatingSystem(app.Name))
            return RejectApp(OtherOperatingSystem);
        if (MentionsOtherArchitecture(app.DisplayName, context) || MentionsOtherArchitecture(app.Name, context))
            return RejectApp(OtherArchitecture);
        if (IsFirmwareTitle(app.DisplayName) || IsFirmwareTitle(app.Name))
            return RejectApp(FirmwareMetadata);
        if (MissingVersion(app.Installed))
            return RejectApp(AppNotInstalled);
        if (MissingVersion(app.Available))
            return RejectApp(ApplicabilityFailed);
        if (OemVersionComparer.TryCompare(app.Available, app.Installed) is int compared && compared < 0)
            return RejectApp(ApplicabilityFailed);

        var checks = new List<string> { CheckVersion, CheckWindows, CheckArchitecture };
        return Accept(checks, "WinGet");
    }

    internal static CompatibilityFilterResult KeepApplicable(
        IReadOnlyList<UpdateEntry> entries,
        CompatibilityContext context,
        bool norwegian = false,
        bool logRejections = false)
    {
        var kept = new List<UpdateEntry>();
        int rejected = 0;
        var at = DateTimeOffset.Now;
        foreach (var entry in entries)
        {
            var decision = Evaluate(entry, context);
            if (!decision.Accepted || !decision.Visible)
            {
                rejected++;
                if (logRejections) LogRejection(entry, decision, context);
                continue;
            }
            Stamp(entry, decision, at, norwegian);
            kept.Add(entry);
        }

        if (logRejections)
            Remember(entries.Count, kept.Count, rejected);
        return new CompatibilityFilterResult
        {
            Updates = kept,
            Discovered = entries.Count,
            Validated = kept.Count,
            Rejected = rejected
        };
    }

    internal static AppFilterResult KeepApplicableApps(
        IReadOnlyList<AppUpdate> apps,
        CompatibilityContext context,
        bool norwegian = false,
        bool logRejections = false)
    {
        var kept = new List<AppUpdate>();
        int rejected = 0;
        var at = DateTimeOffset.Now;
        foreach (var app in apps)
        {
            var decision = EvaluateApp(app, context);
            if (!decision.Accepted || !decision.Visible)
            {
                rejected++;
                if (logRejections) LogAppRejection(app, decision, context);
                continue;
            }
            StampApp(app, decision, at, norwegian);
            kept.Add(app);
        }

        if (logRejections)
            Remember(apps.Count, kept.Count, rejected);
        return new AppFilterResult(kept, apps.Count, kept.Count, rejected);
    }

    internal static List<UpdateEntry> WithoutBlocked(IReadOnlyList<UpdateEntry> entries, ICollection<string>? reasons, CompatibilityContext? context = null)
    {
        context ??= Current();
        var kept = new List<UpdateEntry>();
        foreach (var entry in entries)
        {
            var decision = Evaluate(entry, context);
            if (decision.InstallPermitted)
            {
                kept.Add(entry);
                continue;
            }
            LogRejection(entry, decision, context);
            reasons?.Add((string.IsNullOrWhiteSpace(entry.Title) ? entry.UpdateId : entry.Title) + ": " + decision.Reason);
        }
        return kept;
    }

    internal static List<AppUpdate> WithoutBlockedApps(IReadOnlyList<AppUpdate> apps, ICollection<string>? reasons, CompatibilityContext? context = null)
    {
        context ??= Current();
        var kept = new List<AppUpdate>();
        foreach (var app in apps)
        {
            var decision = EvaluateApp(app, context);
            if (decision.InstallPermitted)
            {
                kept.Add(app);
                continue;
            }
            LogAppRejection(app, decision, context);
            reasons?.Add(app.DisplayName + ": " + decision.Reason);
        }
        return kept;
    }

    /// <summary>
    /// Last check before a WinGet upgrade. A queued install may not have stored the installed version;
    /// firmware titles, a foreign OS, and a foreign architecture are still refused.
    /// </summary>
    internal static bool TryPermitApplication(string name, string id, string installed, string available, out string reason)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            reason = ApplicabilityFailed;
            return false;
        }
        if (IsFirmwareTitle(name))
        {
            var probe = new UpdateEntry
            {
                Title = name,
                Category = "Driver / firmware",
                DriverClassification = "Firmware",
                Source = "WinGet"
            };
            var firmware = Evaluate(probe, Current());
            if (!firmware.InstallPermitted)
            {
                LogRejection(probe, firmware, Current());
                reason = firmware.Reason;
                return false;
            }
        }
        if (MissingVersion(installed))
        {
            if (MentionsOtherOperatingSystem(name) || MentionsOtherArchitecture(name, Current()))
            {
                reason = MentionsOtherOperatingSystem(name) ? OtherOperatingSystem : OtherArchitecture;
                ActivityLog.TryWrite("Compatibility", "REJECTED", new
                {
                    Update = name,
                    Version = available,
                    Source = "WinGet",
                    Result = "REJECTED",
                    Reason = reason,
                    Visible = false,
                    InstallationPermitted = false
                });
                return false;
            }
            reason = "";
            return true;
        }

        var decision = EvaluateApp(new AppUpdate(name, id, installed, available), Current());
        if (decision.InstallPermitted)
        {
            reason = "";
            return true;
        }
        LogAppRejection(new AppUpdate(name, id, installed, available), decision, Current());
        reason = decision.Reason;
        return false;
    }

    internal static void EnsureInstallable(UpdateEntry entry, Action<string>? report = null)
    {
        var context = Current();
        var decision = Evaluate(entry, context);
        if (decision.InstallPermitted) return;
        LogRejection(entry, decision, context);
        string message = "Compatibility rejected: " + (string.IsNullOrWhiteSpace(entry.Title) ? entry.UpdateId : entry.Title) + " — " + decision.Reason;
        report?.Invoke(message);
        throw new InvalidOperationException(message);
    }

    internal static string FormatRejection(UpdateEntry entry, CompatibilityDecision decision, CompatibilityContext context)
    {
        string version = string.IsNullOrWhiteSpace(entry.UnifiedVersion) ? "—" : entry.UnifiedVersion;
        string detectedIds = JoinIds(context.HardwareIds);
        string requiredIds = string.IsNullOrWhiteSpace(decision.RequiredHardwareId) ? "(none)" : decision.RequiredHardwareId;
        return string.Join(Environment.NewLine, new[]
        {
            "Update: " + entry.Title,
            "Version: " + version,
            "Source: " + (string.IsNullOrWhiteSpace(entry.Source) ? decision.Source : entry.Source),
            "Detected Machine Type: " + Display(context.MachineType),
            "Detected BIOS Family: " + Display(context.BiosFamily),
            "Detected hardware identifiers: " + detectedIds,
            "Required Machine Type: " + Display(decision.RequiredMachineType),
            "Required BIOS Family: " + Display(decision.RequiredBiosFamily),
            "Required hardware identifiers: " + requiredIds,
            "Result: " + decision.Result,
            "Reason: " + decision.Reason,
            "Timestamp: " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"),
            "Visible in update list: " + (decision.Visible ? "Yes" : "No"),
            "Installation permitted: " + (decision.InstallPermitted ? "Yes" : "No")
        });
    }

    internal static string Tooltip(IReadOnlyList<string> checks, string source, DateTimeOffset? at, bool norwegian)
    {
        var lines = new List<string>();
        foreach (var check in checks)
        {
            string label = CheckLabel(check, norwegian);
            if (!string.IsNullOrWhiteSpace(label)) lines.Add(label);
        }
        if (!string.IsNullOrWhiteSpace(source))
            lines.Add((norwegian ? "Verifiseringskilde: " : "Verification source: ") + source);
        if (at is DateTimeOffset when)
            lines.Add((norwegian ? "Tidspunkt for verifisering: " : "Verified at: ") + when.ToLocalTime().ToString("dd.MM.yyyy HH:mm"));
        return string.Join(Environment.NewLine, lines);
    }

    internal static void RefreshPresentation(IEnumerable<UpdateEntry> entries, bool norwegian)
    {
        foreach (var entry in entries)
            RefreshEntry(entry, norwegian);
    }

    internal static void RefreshEntry(UpdateEntry entry, bool norwegian)
    {
        if (!entry.ShowVerification)
        {
            entry.VerificationLabel = "";
            entry.VerificationTooltip = "";
            return;
        }
        entry.VerificationLabel = norwegian ? "Verifisert" : "Verified";
        entry.VerificationColorHex = "#107C41";
        entry.VerificationTooltip = Tooltip(entry.VerificationChecks, entry.VerificationSource, entry.VerifiedAt, norwegian);
    }

    internal static void RefreshApp(AppUpdate app, bool norwegian)
    {
        if (!app.ShowVerification)
        {
            app.VerificationLabel = "";
            app.VerificationTooltip = "";
            return;
        }
        app.VerificationLabel = norwegian ? "Verifisert" : "Verified";
        app.VerificationColorHex = "#107C41";
        app.VerificationTooltip = Tooltip(app.VerificationChecks, app.VerificationSource, app.VerifiedAt, norwegian);
    }

    internal static void LogRejection(UpdateEntry entry, CompatibilityDecision decision, CompatibilityContext context)
    {
        ActivityLog.TryWrite("Compatibility", "REJECTED", new
        {
            Report = FormatRejection(entry, decision, context),
            Update = entry.Title,
            Version = entry.UnifiedVersion,
            Source = entry.Source,
            DetectedMachineType = context.MachineType,
            DetectedBiosFamily = context.BiosFamily,
            RequiredBiosFamily = decision.RequiredBiosFamily,
            RequiredMachineType = decision.RequiredMachineType,
            RequiredHardwareId = decision.RequiredHardwareId,
            Result = decision.Result,
            Reason = decision.Reason,
            Visible = decision.Visible,
            InstallationPermitted = decision.InstallPermitted
        });
    }

    private static void LogAppRejection(AppUpdate app, CompatibilityDecision decision, CompatibilityContext context)
    {
        var probe = new UpdateEntry
        {
            Title = app.DisplayName,
            VersionDisplay = app.VersionSummary,
            Source = "WinGet",
            Category = "Application",
            UpdateId = app.Id
        };
        LogRejection(probe, decision, context);
    }

    private static void Stamp(UpdateEntry entry, CompatibilityDecision decision, DateTimeOffset at, bool norwegian)
    {
        entry.ShowVerification = decision.ShowVerification;
        entry.VerificationChecks = decision.Checks.ToList();
        entry.VerificationSource = decision.Source;
        entry.VerifiedAt = at;
        RefreshEntry(entry, norwegian);
    }

    private static void StampApp(AppUpdate app, CompatibilityDecision decision, DateTimeOffset at, bool norwegian)
    {
        app.ShowVerification = decision.ShowVerification;
        app.VerificationChecks = decision.Checks.ToList();
        app.VerificationSource = decision.Source;
        app.VerifiedAt = at;
        RefreshApp(app, norwegian);
    }

    private static CompatibilityDecision EvaluateFirmware(UpdateEntry entry, CompatibilityContext context)
    {
        string title = entry.Title ?? "";
        string requiredFamily = ExtractBiosFamily(title);
        string detectedFamily = string.IsNullOrWhiteSpace(context.BiosFamily)
            ? ExtractBiosFamily(context.BiosVersion)
            : context.BiosFamily.Trim().ToUpperInvariant();
        string requiredMachine = FirstConflictingMachineType(entry, context, out bool machineMismatch, out bool machineMatched);
        string hardwareId = (entry.DriverHardwareId ?? "").Trim();
        bool hardwareMatch = hardwareId.Length > 0 && context.InventoryLoaded && HardwareMatches(hardwareId, context);

        if (!string.IsNullOrEmpty(requiredFamily) && !string.IsNullOrEmpty(detectedFamily) &&
            !requiredFamily.Equals(detectedFamily, StringComparison.OrdinalIgnoreCase))
        {
            return Reject(entry, BiosFamilyMismatch, requiredFamily, machineMismatch ? requiredMachine : "", hardwareId);
        }

        if (machineMismatch)
            return Reject(entry, OtherMachineType, requiredFamily, requiredMachine, hardwareId);

        if (!string.IsNullOrEmpty(requiredFamily) && requiredFamily.Equals(detectedFamily, StringComparison.OrdinalIgnoreCase))
        {
            var checks = new List<string> { CheckBiosFamily };
            if (machineMatched) checks.Add(CheckMachineType);
            AddProduct(checks, context);
            AddManufacturer(checks, entry, context);
            AddVersion(checks, entry);
            return Accept(checks, SourceOf(entry), requiredFamily, machineMatched ? context.MachineType : "");
        }

        if (hardwareMatch)
        {
            var checks = new List<string> { CheckHardwareId };
            AddVersion(checks, entry);
            return Accept(checks, SourceOf(entry), requiredHardwareId: hardwareId);
        }

        return Reject(entry, FirmwareMetadata, requiredFamily, requiredMachine, hardwareId);
    }

    private static CompatibilityDecision EvaluateWindowsSoftware(UpdateEntry entry, CompatibilityContext context)
    {
        var checks = new List<string> { CheckWindows, CheckArchitecture };
        AddVersion(checks, entry);
        return Accept(checks, SourceOf(entry, "Windows Update Agent"));
    }

    private static CompatibilityDecision EvaluateWindowsDriver(UpdateEntry entry, CompatibilityContext context)
    {
        string hardwareId = (entry.DriverHardwareId ?? "").Trim();
        if (hardwareId.Length > 0 && context.InventoryLoaded)
        {
            if (!HardwareMatches(hardwareId, context))
                return Reject(entry, HardwareAbsent, requiredHardwareId: hardwareId);
            var checks = new List<string> { CheckHardwareId, CheckWindows, CheckArchitecture };
            if (ComparedOlder(entry))
                return Reject(entry, ApplicabilityFailed, requiredHardwareId: hardwareId);
            AddVersion(checks, entry);
            return Accept(checks, SourceOf(entry), requiredHardwareId: hardwareId);
        }

        bool fromWindowsUpdate = IsWindowsSource(entry);
        if (fromWindowsUpdate && (entry.DriverAssigned || !context.InventoryLoaded))
        {
            if (ComparedOlder(entry))
                return Reject(entry, ApplicabilityFailed, requiredHardwareId: hardwareId);
            var checks = new List<string> { CheckWindows, CheckArchitecture };
            AddVersion(checks, entry);
            return Accept(checks, SourceOf(entry));
        }

        return Reject(entry, string.IsNullOrEmpty(hardwareId) ? ApplicabilityFailed : HardwareAbsent, requiredHardwareId: hardwareId);
    }

    private static CompatibilityDecision EvaluateOemDriver(UpdateEntry entry, CompatibilityContext context)
    {
        string requiredMachine = FirstConflictingMachineType(entry, context, out bool machineMismatch, out bool machineMatched);
        if (machineMismatch)
            return Reject(entry, OtherMachineType, requiredMachineType: requiredMachine);

        var tokens = DistinctiveTokens(entry.Title);
        bool tokenMatch = tokens.Count > 0 && tokens.Any(token => DeviceNameContains(context, token));
        if (context.InventoryLoaded && tokens.Count > 0 && !tokenMatch)
        {
            string reason = tokens.Any(token => token.Any(char.IsDigit)) ? HardwareRevision : HardwareAbsent;
            return Reject(entry, reason, requiredMachineType: entry.CatalogMachineType);
        }

        if (!machineMatched && !tokenMatch)
            return Reject(entry, ApplicabilityFailed, requiredMachineType: entry.CatalogMachineType);

        if (ComparedOlder(entry))
            return Reject(entry, ApplicabilityFailed, requiredMachineType: context.MachineType);

        var checks = new List<string>();
        if (machineMatched) checks.Add(CheckMachineType);
        AddProduct(checks, context);
        AddManufacturer(checks, entry, context);
        checks.Add(CheckWindows);
        checks.Add(CheckArchitecture);
        AddVersion(checks, entry);
        if (checks.Count == 0) return Reject(entry, ApplicabilityFailed);
        return Accept(checks, SourceOf(entry), requiredMachineType: machineMatched ? context.MachineType : "");
    }

    private static CompatibilityDecision EvaluateApplicationEntry(UpdateEntry entry, CompatibilityContext context)
    {
        if (IsFirmwareTitle(entry.Title))
            return Reject(entry, FirmwareMetadata);
        if (string.IsNullOrWhiteSpace(entry.VersionDisplay) && string.IsNullOrWhiteSpace(entry.UnifiedVersion))
            return Reject(entry, AppNotInstalled);
        var checks = new List<string> { CheckVersion, CheckWindows, CheckArchitecture };
        return Accept(checks, SourceOf(entry, "WinGet"));
    }

    private static CompatibilityDecision Accept(
        List<string> checks,
        string source,
        string requiredBiosFamily = "",
        string requiredMachineType = "",
        string requiredHardwareId = "")
    {
        bool show = checks.Contains(CheckBiosFamily) || checks.Contains(CheckHardwareId) ||
                    checks.Contains(CheckMachineType) || checks.Contains(CheckVersion) ||
                    (checks.Contains(CheckWindows) && checks.Contains(CheckArchitecture));
        return new CompatibilityDecision
        {
            Accepted = true,
            Visible = true,
            InstallPermitted = true,
            ShowVerification = show && checks.Count > 0,
            Result = "ACCEPTED",
            Reason = "",
            RequiredBiosFamily = requiredBiosFamily,
            RequiredMachineType = requiredMachineType,
            RequiredHardwareId = requiredHardwareId,
            Source = source,
            Checks = checks
        };
    }

    private static CompatibilityDecision Reject(
        UpdateEntry entry,
        string reason,
        string requiredBiosFamily = "",
        string requiredMachineType = "",
        string requiredHardwareId = "")
    {
        return new CompatibilityDecision
        {
            Accepted = false,
            Visible = false,
            InstallPermitted = false,
            ShowVerification = false,
            Result = "REJECTED",
            Reason = reason,
            RequiredBiosFamily = requiredBiosFamily,
            RequiredMachineType = requiredMachineType,
            RequiredHardwareId = requiredHardwareId,
            Source = entry.Source ?? ""
        };
    }

    private static CompatibilityDecision RejectApp(string reason) =>
        new()
        {
            Accepted = false,
            Visible = false,
            InstallPermitted = false,
            ShowVerification = false,
            Result = "REJECTED",
            Reason = reason,
            Source = "WinGet"
        };

    private static void AddManufacturer(List<string> checks, UpdateEntry entry, CompatibilityContext context)
    {
        if (string.IsNullOrWhiteSpace(context.Manufacturer)) return;
        string manufacturer = context.Manufacturer.Trim();
        if (manufacturer.Length < 3) return;
        bool inTitle = (entry.Title ?? "").Contains(manufacturer, StringComparison.OrdinalIgnoreCase);
        bool inDriver = (entry.DriverManufacturer ?? "").Contains(manufacturer, StringComparison.OrdinalIgnoreCase);
        if (inTitle || inDriver) checks.Add(CheckManufacturer);
    }

    private static void AddProduct(List<string> checks, CompatibilityContext context)
    {
        if (string.IsNullOrWhiteSpace(context.Product) || string.IsNullOrWhiteSpace(context.MachineType)) return;
        string fromProduct = LenovoOemDriverCatalog.ResolveMachineType(context.Product);
        if (fromProduct.Equals(context.MachineType, StringComparison.OrdinalIgnoreCase))
            checks.Add(CheckProduct);
    }

    private static void AddVersion(List<string> checks, UpdateEntry entry)
    {
        if (MissingVersion(entry.InstalledDriverVersion)) return;
        string offered = string.IsNullOrWhiteSpace(entry.DriverVersionFromWua) ? entry.UnifiedVersion : entry.DriverVersionFromWua;
        if (MissingVersion(offered)) return;
        if (OemVersionComparer.TryCompare(offered, entry.InstalledDriverVersion) is not null)
            checks.Add(CheckVersion);
    }

    private static bool ComparedOlder(UpdateEntry entry)
    {
        if (MissingVersion(entry.InstalledDriverVersion)) return false;
        string offered = string.IsNullOrWhiteSpace(entry.DriverVersionFromWua) ? entry.UnifiedVersion : entry.DriverVersionFromWua;
        if (MissingVersion(offered)) return false;
        return OemVersionComparer.TryCompare(offered, entry.InstalledDriverVersion) is int compared && compared < 0;
    }

    private static string FirstConflictingMachineType(UpdateEntry entry, CompatibilityContext context, out bool mismatch, out bool matched)
    {
        mismatch = false;
        matched = false;
        string detected = (context.MachineType ?? "").Trim();
        var found = new List<string>();
        if (!string.IsNullOrWhiteSpace(entry.CatalogMachineType))
            found.Add(entry.CatalogMachineType.Trim().ToUpperInvariant());
        found.AddRange(MachineTypesInTitle(entry.Title));
        found = found.Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (found.Count == 0 || detected.Length == 0) return found.FirstOrDefault() ?? "";
        if (found.Any(value => value.Equals(detected, StringComparison.OrdinalIgnoreCase)))
        {
            matched = true;
            return detected.ToUpperInvariant();
        }
        mismatch = true;
        return found[0];
    }

    private static List<string> MachineTypesInTitle(string? title)
    {
        var found = new List<string>();
        if (string.IsNullOrWhiteSpace(title)) return found;
        foreach (Match match in Regex.Matches(title, @"\b[A-Za-z0-9]{4}\b"))
        {
            string text = match.Value;
            if (!text.Any(char.IsDigit) || !text.Any(char.IsLetter)) continue;
            found.Add(text.ToUpperInvariant());
        }
        return found;
    }

    private static List<string> DistinctiveTokens(string? title)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(title)) return tokens;
        foreach (Match match in Regex.Matches(title, @"[A-Za-z0-9]{4,}"))
        {
            string token = match.Value.ToUpperInvariant();
            if (StopWords.Contains(token)) continue;
            if (token.Length == 4 && int.TryParse(token, out int year) && year is >= 1990 and <= 2100) continue;
            if (!token.Any(char.IsDigit) && token.Length < 6) continue;
            if (ExtractBiosFamily(token).Length > 0 && LenovoCode.IsMatch(token)) continue;
            tokens.Add(token);
        }
        return tokens;
    }

    private static bool DeviceNameContains(CompatibilityContext context, string token)
    {
        foreach (var name in context.DeviceNames)
        {
            if (!string.IsNullOrWhiteSpace(name) && name.Contains(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool HardwareMatches(string hardwareId, CompatibilityContext context)
    {
        string hardware = NormalizeId(hardwareId);
        if (hardware.Length == 0) return false;
        foreach (var raw in context.HardwareIds)
        {
            string id = NormalizeId(raw);
            if (id.Length == 0) continue;
            if (id.Equals(hardware, StringComparison.Ordinal) ||
                id.StartsWith(hardware + "\\", StringComparison.Ordinal) ||
                id.StartsWith(hardware + "&", StringComparison.Ordinal) ||
                hardware.StartsWith(id + "\\", StringComparison.Ordinal) ||
                hardware.StartsWith(id + "&", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static string NormalizeId(string value) =>
        (value ?? "").Trim().Replace('/', '\\').ToUpperInvariant();

    private static bool IsFirmware(UpdateEntry entry) =>
        string.Equals(entry.DriverClassification, "Firmware", StringComparison.OrdinalIgnoreCase) ||
        IsFirmwareTitle(entry.Title) ||
        IsFirmwareTitle(entry.DriverClass);

    internal static bool IsFirmwareTitle(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return Regex.IsMatch(text, @"\b(BIOS|UEFI|Firmware|Fastvare)\b", RegexOptions.IgnoreCase);
    }

    private static bool IsDriver(UpdateEntry entry) =>
        string.Equals(entry.Category, "Driver / firmware", StringComparison.OrdinalIgnoreCase);

    private static bool IsOemDriver(UpdateEntry entry) =>
        IsDriver(entry) &&
        string.IsNullOrWhiteSpace(entry.UpdateId) &&
        (entry.OpensExternalUrl || (entry.Source ?? "").StartsWith("OEM", StringComparison.OrdinalIgnoreCase));

    private static bool IsApplication(UpdateEntry entry) =>
        string.Equals(entry.Category, "Application", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(entry.Source, "WinGet", StringComparison.OrdinalIgnoreCase);

    private static bool IsWindowsSoftware(UpdateEntry entry) =>
        entry.OpensWindowsUpdate ||
        string.Equals(entry.Category, "Versjonsoppgradering", StringComparison.OrdinalIgnoreCase) ||
        IsWindowsSource(entry) ||
        !string.IsNullOrWhiteSpace(entry.UpdateId);

    private static bool IsWindowsSource(UpdateEntry entry)
    {
        string source = entry.Source ?? "";
        return source.Contains("WUA", StringComparison.OrdinalIgnoreCase) ||
               source.Contains("Windows Update", StringComparison.OrdinalIgnoreCase);
    }

    private static bool MentionsOtherOperatingSystem(string? title) =>
        !string.IsNullOrWhiteSpace(title) && OtherWindows.IsMatch(title);

    private static bool MentionsOtherArchitecture(string? title, CompatibilityContext context)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        bool arm = Regex.IsMatch(title, @"\bARM64\b", RegexOptions.IgnoreCase);
        bool x86 = Regex.IsMatch(title, @"\b(x86|Win32|32-bit)\b", RegexOptions.IgnoreCase);
        bool x64 = Regex.IsMatch(title, @"\b(x64|64-bit|AMD64)\b", RegexOptions.IgnoreCase);
        string arch = context.Architecture ?? "";
        bool thisArm = arch.StartsWith("Arm", StringComparison.OrdinalIgnoreCase);
        bool thisX86 = arch.Equals("X86", StringComparison.OrdinalIgnoreCase);
        if (thisArm) return (x64 || x86) && !arm;
        if (thisX86) return (x64 || arm) && !x86;
        return arm || (x86 && !x64);
    }

    private static string SourceOf(UpdateEntry entry, string fallback = "")
    {
        if (!string.IsNullOrWhiteSpace(entry.Source)) return entry.Source;
        return fallback;
    }

    private static bool MissingVersion(string? value) =>
        OemVersionComparer.IsBlank(value);

    private static string Display(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    private static string JoinIds(IReadOnlyList<string> ids)
    {
        var values = ids.Where(id => !string.IsNullOrWhiteSpace(id)).Take(8).ToList();
        return values.Count == 0 ? "(none)" : string.Join(", ", values);
    }

    private static string CheckLabel(string check, bool norwegian) => check switch
    {
        CheckManufacturer => norwegian ? "Produsent kontrollert" : "Manufacturer checked",
        CheckMachineType => norwegian ? "Maskintype kontrollert" : "Machine type checked",
        CheckProduct => norwegian ? "Produktnummer kontrollert" : "Product number checked",
        CheckHardwareId => norwegian ? "Maskinvare-ID kontrollert" : "Hardware ID checked",
        CheckBiosFamily => norwegian ? "BIOS-familie kontrollert" : "BIOS family checked",
        CheckWindows => norwegian ? "Windows-versjon kontrollert" : "Windows version checked",
        CheckArchitecture => norwegian ? "Arkitektur kontrollert" : "Architecture checked",
        CheckVersion => norwegian ? "Versjonskontroll gjennomført" : "Version check completed",
        CheckSignature => norwegian ? "Digital signatur kontrollert" : "Digital signature checked",
        CheckIntegrity => norwegian ? "Pakkeintegritet kontrollert" : "Package integrity checked",
        _ => ""
    };

    private static void Remember(int discovered, int validated, int rejected)
    {
        LastDiscovered = discovered;
        LastValidated = validated;
        LastRejected = rejected;
        TotalDiscovered += discovered;
        TotalValidated += validated;
        TotalRejected += rejected;
        if (rejected > 0)
        {
            ActivityLog.TryWrite("Compatibility", "Summary", new
            {
                Discovered = discovered,
                Validated = validated,
                Rejected = rejected,
                TotalDiscovered,
                TotalValidated,
                TotalRejected
            });
        }
    }

    private static string CurrentOs()
    {
        try
        {
            var version = Environment.OSVersion.Version;
            if (version.Major >= 10 && version.Build >= 22000) return "Windows 11";
            if (version.Major >= 10) return "Windows 10";
        }
        catch { /* registry-less hosts */ }
        return "Windows";
    }

    private static string ReadBiosVersion()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (key is null) return "";
            foreach (var name in new[] { "BIOSVersion", "SystemBiosVersion" })
            {
                switch (key.GetValue(name))
                {
                    case string text when !string.IsNullOrWhiteSpace(text):
                        return text.Trim();
                    case string[] parts:
                        string? last = parts.LastOrDefault(part => !string.IsNullOrWhiteSpace(part));
                        if (!string.IsNullOrWhiteSpace(last)) return last.Trim();
                        break;
                }
            }
        }
        catch { /* BIOS version stays unknown and firmware then fails closed */ }
        return "";
    }

    private readonly record struct InventoryRead(bool Loaded, IReadOnlyList<string> Names, IReadOnlyList<string> Ids);

    private static InventoryRead TryReadInventory()
    {
        try
        {
            const string script = "$ErrorActionPreference='Stop'; @(Get-CimInstance Win32_PnPEntity | Where-Object { $_.Name -and $_.DeviceID } | ForEach-Object { [pscustomobject]@{ Name=[string]$_.Name; DeviceId=[string]$_.DeviceID } }) | ConvertTo-Json -Compress -Depth 3";
            var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -NonInteractive -EncodedCommand " + encoded,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = false,
                    StandardOutputEncoding = System.Text.Encoding.UTF8
                }
            };
            process.Start();
            var outputTask = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(12000))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return new InventoryRead(false, Array.Empty<string>(), Array.Empty<string>());
            }
            if (process.ExitCode != 0) return new InventoryRead(false, Array.Empty<string>(), Array.Empty<string>());
            string output = outputTask.GetAwaiter().GetResult();
            if (string.IsNullOrWhiteSpace(output)) return new InventoryRead(false, Array.Empty<string>(), Array.Empty<string>());
            using var doc = JsonDocument.Parse(output);
            var names = new List<string>();
            var ids = new List<string>();
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in doc.RootElement.EnumerateArray())
                    ReadDevice(item, names, ids);
            }
            else if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                ReadDevice(doc.RootElement, names, ids);
            }
            return names.Count == 0 && ids.Count == 0
                ? new InventoryRead(false, names, ids)
                : new InventoryRead(true, names, ids);
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Device inventory unavailable: " + ex.Message);
            return new InventoryRead(false, Array.Empty<string>(), Array.Empty<string>());
        }
    }

    private static void ReadDevice(JsonElement item, List<string> names, List<string> ids)
    {
        if (item.ValueKind != JsonValueKind.Object) return;
        if (item.TryGetProperty("Name", out var name) && name.ValueKind == JsonValueKind.String)
        {
            string text = name.GetString() ?? "";
            if (!string.IsNullOrWhiteSpace(text)) names.Add(text);
        }
        if (item.TryGetProperty("DeviceId", out var id) && id.ValueKind == JsonValueKind.String)
        {
            string text = id.GetString() ?? "";
            if (!string.IsNullOrWhiteSpace(text)) ids.Add(text);
        }
    }
}
