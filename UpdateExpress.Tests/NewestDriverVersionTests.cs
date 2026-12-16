using UpdateExpress.Models;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class NewestDriverVersionTests
{
    [Fact]
    public void Same_firmware_title_keeps_only_the_newest_version()
    {
        var entries = new List<UpdateEntry>
        {
            Firmware("Lenovo Ltd. Firmware Driver Update - 1.0.0.18", "1.0.0.18"),
            Firmware("Lenovo Ltd. Firmware Driver Update - 1.0.0.30", "1.0.0.30"),
            Firmware("Lenovo Ltd. Firmware Driver Update - 7.2.5.1", "7.2.5.1"),
            Firmware("Realtek Audio Driver - 6.0.9882.1", "6.0.9882.1", "HDAUDIO\\FUNC_01")
        };

        var kept = WindowsUpdateReader.KeepNewestDriverVersions(entries);

        Assert.Equal(2, kept.Count);
        Assert.Contains(kept, e => e.DriverVersionFromWua == "7.2.5.1");
        Assert.Contains(kept, e => e.DriverVersionFromWua == "6.0.9882.1");
    }

    [Fact]
    public void A_different_hardware_id_keeps_its_own_newest_version()
    {
        var entries = new List<UpdateEntry>
        {
            Firmware("Wireless LAN Driver - 1.0.0.1", "1.0.0.1", "PCI\\VEN_14C3"),
            Firmware("Wireless LAN Driver - 2.0.0.1", "2.0.0.1", "PCI\\VEN_10EC")
        };

        var kept = WindowsUpdateReader.KeepNewestDriverVersions(entries);

        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void Older_and_same_installed_versions_are_hidden_unless_assigned()
    {
        var entries = new List<UpdateEntry>
        {
            Firmware("Mouse Driver - 1.0.0.1", "1.0.0.1", status: "Older"),
            Firmware("Mouse Driver - 1.0.0.1", "1.0.0.1", status: "Same version"),
            Firmware("Mouse Driver - 2.0.0.1", "2.0.0.1", status: "Older", assigned: true)
        };

        var kept = WindowsUpdateReader.KeepNewestDriverVersions(entries);

        Assert.Single(kept);
        Assert.True(kept[0].DriverAssigned);
    }

    private static UpdateEntry Firmware(string title, string version, string hardwareId = "", string status = "Firmware", bool assigned = false) =>
        new()
        {
            Category = "Driver / firmware",
            Title = title,
            DriverVersionFromWua = version,
            DriverHardwareId = hardwareId,
            DriverStatus = status,
            DriverAssigned = assigned
        };
}
