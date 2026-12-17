using System.Globalization;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class DriveHealthReaderTests
{
    [Theory]
    [InlineData("Healthy", null, "Good")]
    [InlineData("Warning", null, "Caution")]
    [InlineData("Unhealthy", null, "Bad")]
    [InlineData("Healthy", true, "Bad")]
    [InlineData("", null, "Unknown")]
    public void Health_level_from_windows_status_and_predict_failure(string status, bool? predict, string expected)
    {
        Assert.Equal(Enum.Parse<DriveHealthLevel>(expected), DriveHealthReader.LevelFromHealthStatus(status, predict));
    }

    [Fact]
    public void Capacity_uses_decimal_gigabytes()
    {
        string expected = (512_110_000_000 / (1000.0 * 1000.0 * 1000.0)).ToString("0.0", CultureInfo.CurrentCulture) + " GB";
        Assert.Equal(expected, DriveHealthReader.FormatBytes(512_110_000_000));
    }

    [Fact]
    public void Summary_rows_include_admin_fallback_when_reliability_missing()
    {
        var drive = new DriveHealthInfo
        {
            HealthStatus = "Healthy",
            OperationalStatus = "OK",
            Level = DriveHealthLevel.Good,
            ReliabilityCountersAvailable = false
        };
        var rows = DriveHealthReader.BuildSummaryRows(drive, norwegian: false);
        Assert.Contains(rows, r => r.Id == "RC" && r.Raw.Contains("administrator", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Parse_accepts_single_disk_json_object_from_powershell_51()
    {
        // One physical disk: ConvertTo-Json without -InputObject @() emits a bare object.
        const string json = """
            {"DiskNumber":0,"FriendlyName":"7000V9LN","Model":"7000V9LN","SerialNumber":"ABC123",
             "Firmware":"1.0","Interface":"SCSI","BusType":"NVMe","MediaType":"SSD","Letters":"C:",
             "Size":512110190592,"HealthStatus":"Healthy","OperationalStatus":"OK","Temperature":38,
             "Wear":1,"PowerOnHours":120,"ReadErrors":0,"WriteErrors":0,"Reliability":true,
             "PredictFailure":false,"SmartAvailable":true}
            """;
        var drives = DriveHealthReader.Parse(json);
        Assert.Single(drives);
        Assert.Equal("7000V9LN", drives[0].Model);
        Assert.Equal(DriveHealthLevel.Good, drives[0].Level);
        Assert.Equal(38, drives[0].TemperatureC);
    }

    [Fact]
    public void Parse_accepts_disk_json_array()
    {
        const string json = """
            [{"DiskNumber":0,"Model":"DiskA","HealthStatus":"Healthy","Size":1000},
             {"DiskNumber":1,"Model":"DiskB","HealthStatus":"Warning","Size":2000}]
            """;
        var drives = DriveHealthReader.Parse(json);
        Assert.Equal(2, drives.Count);
        Assert.Equal("DiskA", drives[0].Model);
        Assert.Equal(DriveHealthLevel.Caution, drives[1].Level);
    }
}
