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
}
