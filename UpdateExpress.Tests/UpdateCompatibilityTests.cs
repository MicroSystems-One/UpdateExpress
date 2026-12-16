using UpdateExpress.Models;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class UpdateCompatibilityTests
{
    private static CompatibilityContext Pc() => new()
    {
        Manufacturer = "Lenovo",
        Model = "ThinkCentre Neo 55q Gen 6",
        Product = "13GN00ABMX",
        MachineType = "13GN",
        BiosVersion = "M66KT22A",
        BiosFamily = "M66KT",
        OperatingSystem = "Windows 11",
        Architecture = "X64",
        InventoryLoaded = true,
        DeviceNames = new[] { "Intel(R) UHD Graphics", "MediaTek Wi-Fi 6E MT7925", "Realtek RTL8922AE" },
        HardwareIds = new[] { @"PCI\VEN_8086&DEV_A7A0\4&ABC", @"PCI\VEN_14C3&DEV_7925\5&DEF" }
    };

    [Fact]
    public void BiosFamily_IsTheLetterPrefix()
    {
        Assert.Equal("M65KT", UpdateCompatibility.ExtractBiosFamily("Lenovo Flash BIOS Update M65KT18A"));
        Assert.Equal("M66KT", UpdateCompatibility.ExtractBiosFamily("M66KT22A"));
        Assert.Equal("", UpdateCompatibility.ExtractBiosFamily("1.22"));
    }

    [Fact]
    public void LenovoBios_ForAnotherFamily_IsRejected_AndMustNotBeInstalled()
    {
        var bios = new UpdateEntry
        {
            Title = "Lenovo Flash BIOS Update M65KT18A",
            Category = "Driver / firmware",
            DriverClassification = "Firmware",
            Source = "OEM / Lenovo",
            ExternalUrl = "https://example.test/M65KT18A.exe",
            KB = "OEM",
            CatalogMachineType = "13GN",
            DriverManufacturer = "Lenovo"
        };
        var context = Pc();
        var decision = UpdateCompatibility.Evaluate(bios, context);

        Assert.False(decision.Accepted);
        Assert.False(decision.Visible);
        Assert.False(decision.InstallPermitted);
        Assert.False(decision.ShowVerification);
        Assert.Equal("REJECTED", decision.Result);
        Assert.Equal("BIOS family and machine type mismatch.", decision.Reason);
        Assert.Equal("M65KT", decision.RequiredBiosFamily);

        string report = UpdateCompatibility.FormatRejection(bios, decision, context);
        Assert.Contains("Update: Lenovo Flash BIOS Update M65KT18A", report);
        Assert.Contains("Detected Machine Type: 13GN", report);
        Assert.Contains("Detected BIOS Family: M66KT", report);
        Assert.Contains("Required BIOS Family: M65KT", report);
        Assert.Contains("Result: REJECTED", report);
        Assert.Contains("Reason: BIOS family and machine type mismatch.", report);
        Assert.Contains("Visible in update list: No", report);
        Assert.Contains("Installation permitted: No", report);
        Assert.DoesNotContain(decision.Checks, check => check is "signature" or "integrity");
    }

    [Fact]
    public void WindowsSecurityUpdate_WithoutOemMetadata_StaysVisibleAndVerified()
    {
        var security = new UpdateEntry
        {
            Title = "2026-12 Cumulative Update for Windows 11 for x64-based Systems (KB9999999)",
            Category = "Programvare / sikkerhet",
            Source = "WUA / Software",
            UpdateId = "security-1",
            KB = "KB9999999",
            IsSecurityUpdate = true,
            SafeDefault = true
        };
        var decision = UpdateCompatibility.Evaluate(security, Pc());
        Assert.True(decision.Visible);
        Assert.True(decision.InstallPermitted);
        Assert.True(decision.ShowVerification);
        Assert.Contains("windows", decision.Checks);
        Assert.Contains("architecture", decision.Checks);
        Assert.DoesNotContain("biosFamily", decision.Checks);
        Assert.DoesNotContain("manufacturer", decision.Checks);
        Assert.DoesNotContain("signature", decision.Checks);
        Assert.DoesNotContain("integrity", decision.Checks);

        string tooltip = UpdateCompatibility.Tooltip(decision.Checks, decision.Source, new DateTimeOffset(2026, 12, 16, 18, 0, 0, TimeSpan.FromHours(1)), norwegian: true);
        Assert.Contains("Windows-versjon kontrollert", tooltip);
        Assert.Contains("Arkitektur kontrollert", tooltip);
        Assert.Contains("Verifiseringskilde: WUA / Software", tooltip);
        Assert.DoesNotContain("BIOS", tooltip);
        Assert.DoesNotContain("Digital signatur", tooltip);
        Assert.DoesNotContain("Pakkeintegritet", tooltip);
        Assert.DoesNotContain("Produsent", tooltip);
    }

    [Fact]
    public void Filter_DropsIncompatibleBios_AndKeepsTheSecurityUpdate()
    {
        var bios = new UpdateEntry
        {
            Title = "Lenovo Flash BIOS Update M65KT18A",
            Category = "Driver / firmware",
            DriverClassification = "Firmware",
            Source = "OEM / Lenovo",
            ExternalUrl = "https://example.test/M65KT18A.exe",
            CatalogMachineType = "13GN"
        };
        var security = new UpdateEntry
        {
            Title = "2026-12 Cumulative Update for Windows 11 for x64-based Systems (KB9999999)",
            Category = "Programvare / sikkerhet",
            Source = "WUA / Software",
            UpdateId = "security-1",
            IsSecurityUpdate = true,
            SafeDefault = true
        };

        var result = UpdateCompatibility.KeepApplicable(new[] { bios, security }, Pc(), norwegian: true, logRejections: false);

        Assert.Equal(2, result.Discovered);
        Assert.Equal(1, result.Validated);
        Assert.Equal(1, result.Rejected);
        Assert.Single(result.Updates);
        Assert.Equal("security-1", result.Updates[0].UpdateId);
        Assert.True(result.Updates[0].ShowVerification);
        Assert.Equal("Verifisert", result.Updates[0].VerificationLabel);
        Assert.DoesNotContain("BIOS", result.Updates[0].VerificationTooltip);
        Assert.DoesNotContain("Digital signatur", result.Updates[0].VerificationTooltip);
    }

    [Fact]
    public void Driver_ForAbsentHardwareId_IsRejected_WhenInventoryIsLoaded()
    {
        var driver = new UpdateEntry
        {
            Title = "Realtek Audio",
            Category = "Driver / firmware",
            Source = "WUA / Driver",
            UpdateId = "driver-absent",
            DriverHardwareId = @"PCI\VEN_10EC&DEV_FFFF",
            DriverAssigned = true
        };
        var decision = UpdateCompatibility.Evaluate(driver, Pc());
        Assert.False(decision.Visible);
        Assert.False(decision.InstallPermitted);
        Assert.Equal("Driver for hardware that is not present.", decision.Reason);
        Assert.Equal(@"PCI\VEN_10EC&DEV_FFFF", decision.RequiredHardwareId);
    }

    [Fact]
    public void WindowsDriver_WithoutInventory_StaysVisible_WithoutClaimingHardwareId()
    {
        var driver = new UpdateEntry
        {
            Title = "Intel UHD Graphics",
            Category = "Driver / firmware",
            Source = "WUA / Driver",
            UpdateId = "driver-unknown-inventory",
            DriverHardwareId = @"PCI\VEN_8086&DEV_A7A0",
            DriverAssigned = true
        };
        var context = Pc();
        context = new CompatibilityContext
        {
            Manufacturer = context.Manufacturer,
            MachineType = context.MachineType,
            BiosFamily = context.BiosFamily,
            OperatingSystem = context.OperatingSystem,
            Architecture = context.Architecture,
            InventoryLoaded = false
        };
        var decision = UpdateCompatibility.Evaluate(driver, context);
        Assert.True(decision.Visible);
        Assert.True(decision.InstallPermitted);
        Assert.DoesNotContain("hardwareId", decision.Checks);
        Assert.DoesNotContain("signature", decision.Checks);
    }

    [Fact]
    public void Firmware_WithoutFamilyOrHardwareMatch_IsRejected()
    {
        var firmware = new UpdateEntry
        {
            Title = "Lenovo Ltd. Firmware Driver Update",
            Category = "Driver / firmware",
            DriverClassification = "Firmware",
            Source = "WUA / Driver",
            UpdateId = "fw-generic"
        };
        var decision = UpdateCompatibility.Evaluate(firmware, Pc());
        Assert.False(decision.Visible);
        Assert.False(decision.InstallPermitted);
        Assert.Equal("Firmware update with insufficient compatibility metadata.", decision.Reason);
    }

    [Fact]
    public void MatchingBiosFamily_IsVerified_WithoutSignatureClaims()
    {
        var bios = new UpdateEntry
        {
            Title = "Lenovo Flash BIOS Update M66KT22A",
            Category = "Driver / firmware",
            DriverClassification = "Firmware",
            Source = "OEM / Lenovo",
            ExternalUrl = "https://example.test/M66KT22A.exe",
            CatalogMachineType = "13GN",
            DriverManufacturer = "Lenovo",
            DriverVersionFromWua = "M66KT22A",
            InstalledDriverVersion = "M66KT18A"
        };
        var decision = UpdateCompatibility.Evaluate(bios, Pc());
        Assert.True(decision.Visible);
        Assert.True(decision.InstallPermitted);
        Assert.True(decision.ShowVerification);
        Assert.Contains("biosFamily", decision.Checks);
        Assert.Contains("machineType", decision.Checks);
        Assert.Contains("product", decision.Checks);
        Assert.Contains("manufacturer", decision.Checks);
        Assert.DoesNotContain("signature", decision.Checks);
        Assert.DoesNotContain("integrity", decision.Checks);

        string tooltip = UpdateCompatibility.Tooltip(decision.Checks, decision.Source, DateTimeOffset.Now, norwegian: true);
        Assert.Contains("BIOS-familie kontrollert", tooltip);
        Assert.Contains("Maskintype kontrollert", tooltip);
        Assert.Contains("Produktnummer kontrollert", tooltip);
        Assert.Contains("Produsent kontrollert", tooltip);
        Assert.DoesNotContain("Digital signatur", tooltip);
        Assert.DoesNotContain("Pakkeintegritet", tooltip);
        Assert.DoesNotContain("Maskinvare-ID", tooltip);
    }

    [Fact]
    public void OemDriver_ForAnotherChip_IsRejected()
    {
        var driver = new UpdateEntry
        {
            Title = "MediaTek Wi-Fi MT7920",
            Category = "Driver / firmware",
            Source = "OEM / Lenovo",
            ExternalUrl = "https://example.test/mt7920.exe",
            CatalogMachineType = "13GN",
            DriverManufacturer = "Lenovo"
        };
        var decision = UpdateCompatibility.Evaluate(driver, Pc());
        Assert.False(decision.Visible);
        Assert.False(decision.InstallPermitted);
        Assert.Equal("Driver intended for another hardware revision.", decision.Reason);
    }

    [Fact]
    public void PresentChip_IsVerified_WithoutBiosChecks()
    {
        var driver = new UpdateEntry
        {
            Title = "MediaTek Wi-Fi MT7925",
            Category = "Driver / firmware",
            Source = "OEM / Lenovo",
            ExternalUrl = "https://example.test/mt7925.exe",
            CatalogMachineType = "13GN",
            DriverManufacturer = "Lenovo"
        };
        var decision = UpdateCompatibility.Evaluate(driver, Pc());
        Assert.True(decision.Visible);
        Assert.True(decision.ShowVerification);
        Assert.DoesNotContain("biosFamily", decision.Checks);
        string tooltip = UpdateCompatibility.Tooltip(decision.Checks, "OEM / Lenovo", DateTimeOffset.Now, norwegian: true);
        Assert.Contains("Maskintype kontrollert", tooltip);
        Assert.DoesNotContain("BIOS", tooltip);
    }

    [Fact]
    public void Application_NotInstalled_IsRejected_InstalledUpgrade_IsVerifiedWithoutBios()
    {
        var missing = UpdateCompatibility.EvaluateApp(new AppUpdate("WordCraft", "ArtCraft.WordCraft", "", "0.21.0"), Pc());
        Assert.False(missing.Visible);
        Assert.False(missing.InstallPermitted);
        Assert.Equal("Software update for an application that is not installed.", missing.Reason);

        var upgrade = UpdateCompatibility.EvaluateApp(new AppUpdate("WordCraft", "ArtCraft.WordCraft", "0.20.1", "0.21.0"), Pc());
        Assert.True(upgrade.Visible);
        Assert.True(upgrade.InstallPermitted);
        Assert.Contains("version", upgrade.Checks);
        Assert.DoesNotContain("biosFamily", upgrade.Checks);
        string tooltip = UpdateCompatibility.Tooltip(upgrade.Checks, "WinGet", DateTimeOffset.Now, norwegian: true);
        Assert.Contains("Versjonskontroll gjennomført", tooltip);
        Assert.DoesNotContain("BIOS", tooltip);
        Assert.DoesNotContain("Digital signatur", tooltip);
    }

    [Fact]
    public void PackageForAnotherOperatingSystem_IsRejected()
    {
        var update = new UpdateEntry
        {
            Title = "Driver for Windows 7 x64",
            Category = "Programvare / sikkerhet",
            Source = "WUA / Software",
            UpdateId = "old-os"
        };
        var decision = UpdateCompatibility.Evaluate(update, Pc());
        Assert.False(decision.Visible);
        Assert.False(decision.InstallPermitted);
        Assert.Equal("Update intended for another operating system.", decision.Reason);
    }
}
