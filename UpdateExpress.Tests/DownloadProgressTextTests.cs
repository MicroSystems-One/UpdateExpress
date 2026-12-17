using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class DownloadProgressTextTests
{
    [Fact]
    public void Bytes_win_over_a_reported_zero_percent()
    {
        long downloaded = 240L * 1024 * 1024;
        long total = 1200L * 1024 * 1024;
        Assert.Equal(20, WuaProgressText.ResolvePercent(0, downloaded, total));
    }

    [Fact]
    public void Unknown_size_keeps_the_reported_percent()
    {
        Assert.Equal(40, WuaProgressText.ResolvePercent(40, 0, 0));
        Assert.Equal(-1, WuaProgressText.ResolvePercent(-1, 0, 0));
    }

    [Fact]
    public void Large_download_shows_size_and_a_running_clock()
    {
        long downloaded = 240L * 1024 * 1024;
        long total = 1200L * 1024 * 1024;
        string text = WuaProgressText.Stage(
            norwegian: true, "download", "KB4022619", 1, 1, 20,
            downloaded, total, TimeSpan.FromSeconds(75));

        Assert.Contains("KB4022619", text);
        Assert.Contains("MB", text);
        Assert.Contains("av", text);
        Assert.Contains("20%", text);
        Assert.Contains("01:15", text);
        Assert.DoesNotContain("venter på data", text);
    }

    [Fact]
    public void Download_with_no_bytes_yet_says_it_is_waiting()
    {
        string text = WuaProgressText.Stage(true, "download", "KB4022619", 1, 1, 0);
        Assert.Contains("venter på data", text);

        string sized = WuaProgressText.Stage(
            true, "download", "KB4022619", 1, 1, 0, 0, 1536L * 1024 * 1024, TimeSpan.FromSeconds(12));
        Assert.Contains("MB", sized);
        Assert.Contains("0%", sized);
        Assert.Contains("00:12", sized);
        Assert.DoesNotContain("venter på data", sized);
    }

    [Fact]
    public void Received_bytes_without_a_total_still_show_the_amount()
    {
        string text = WuaProgressText.Transfer(false, 12L * 1024 * 1024, 0, -1);
        Assert.Contains("MB", text);
        Assert.Contains("downloaded", text);
    }

    [Fact]
    public void Oem_package_label_shows_size_and_percent()
    {
        long downloaded = 300L * 1024 * 1024;
        long total = 1200L * 1024 * 1024;
        string text = WuaProgressText.OemPackage(
            norwegian: false, "Realtek Audio", 1, 1, downloaded, total);

        Assert.Contains("OEM package", text);
        Assert.Contains("Realtek Audio", text);
        Assert.Contains("MB", text);
        Assert.Contains("25%", text);
        Assert.DoesNotContain("updates", text);
    }

    [Fact]
    public void Oem_package_batch_index_is_included()
    {
        string text = WuaProgressText.OemPackage(
            norwegian: true, "NVIDIA Graphics", 2, 3, 10L * 1024 * 1024, 0);

        Assert.Contains("OEM-pakke", text);
        Assert.Contains("2 av 3", text);
        Assert.Contains("NVIDIA Graphics", text);
        Assert.Contains("lastet ned", text);
    }
}
