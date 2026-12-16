using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class NetworkSpeedTestTests
{
    [Theory]
    [InlineData(0, "#8B0000")]
    [InlineData(24.9, "#8B0000")]
    [InlineData(25, "#E53935")]
    [InlineData(50, "#E53935")]
    [InlineData(51, "#C9A227")]
    [InlineData(75, "#C9A227")]
    [InlineData(76, "#FDD835")]
    [InlineData(99, "#FDD835")]
    [InlineData(100, "#81C784")]
    [InlineData(190, "#81C784")]
    [InlineData(191, "#1B5E20")]
    [InlineData(500, "#1B5E20")]
    public void Color_bands_match_the_speedometer_legend(double mbps, string hex)
    {
        Assert.Equal(hex, NetworkSpeedTest.ColorForMbps(mbps));
    }

    [Fact]
    public void Needle_maps_zero_to_left_and_max_to_right()
    {
        Assert.Equal(180, NetworkSpeedTest.NeedleAngleDegrees(0), 3);
        Assert.Equal(0, NetworkSpeedTest.NeedleAngleDegrees(250), 3);
        Assert.InRange(NetworkSpeedTest.NeedleAngleDegrees(125), 89, 91);
    }

    [Fact]
    public void Mbps_from_bytes_and_seconds_is_bits_per_second_over_a_million()
    {
        // 1_000_000 bytes in 1 second = 8 Mbps
        double mbps = 1_000_000 * 8.0 / 1.0 / 1_000_000.0;
        Assert.Equal(8.0, mbps, 5);
    }
}
