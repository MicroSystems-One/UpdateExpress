using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class RepairImageAdviceTests
{
    private const string WimInfo = """
        Index : 1
        Name : Windows Server 2016 Standard
        Description : Windows Server 2016 Standard

        Index : 2
        Name : Windows Server 2016 Standard (Desktop Experience)
        Description : Windows Server 2016 Standard (Desktop Experience)

        Index : 4
        Name : Windows Server 2016 Datacenter (Desktop Experience)
        """;

    [Fact]
    public void Recommend_NamesTheInstalledWindowsVersion()
    {
        string text = RepairImageAdvice.Recommend("Windows Server 2016 Standard");
        Assert.Contains("Windows Server 2016 Standard", text, StringComparison.Ordinal);
        Assert.Contains(@"sources\install.esd", text, StringComparison.Ordinal);
        Assert.Contains("same Windows version", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveInstallImage_FindsSourcesInstallEsdInAFolder()
    {
        string root = Path.Combine(Path.GetTempPath(), "ue-image-" + Guid.NewGuid().ToString("N"));
        string esd = Path.Combine(root, "sources", "install.esd");
        Directory.CreateDirectory(Path.GetDirectoryName(esd)!);
        File.WriteAllBytes(esd, new byte[] { 1 });
        try
        {
            Assert.Equal(Path.GetFullPath(esd), RepairImageAdvice.ResolveInstallImage(root));
            Assert.Equal(Path.GetFullPath(esd), RepairImageAdvice.ResolveInstallImage(esd));
            Assert.Null(RepairImageAdvice.ResolveInstallImage(Path.Combine(root, "sources", "boot.wim")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ParseWimInfo_ReadsIndexAndName()
    {
        var images = RepairImageAdvice.ParseWimInfo(WimInfo);
        Assert.Equal(3, images.Count);
        Assert.Equal(2, images[1].Index);
        Assert.Equal("Windows Server 2016 Standard (Desktop Experience)", images[1].Name);
    }

    [Fact]
    public void ChooseIndex_PrefersDesktopExperienceForAServerWithADesktop()
    {
        var images = RepairImageAdvice.ParseWimInfo(WimInfo);
        Assert.Equal(2, RepairImageAdvice.ChooseIndex(images, "Windows Server 2016 Standard", preferDesktopExperience: true));
        Assert.Equal(4, RepairImageAdvice.ChooseIndex(images, "Windows Server 2016 Datacenter", preferDesktopExperience: true));
    }

    [Fact]
    public void ChooseIndex_PrefersTheImageWithoutDesktopExperienceForServerCore()
    {
        var images = RepairImageAdvice.ParseWimInfo(WimInfo);
        Assert.Equal(1, RepairImageAdvice.ChooseIndex(images, "Windows Server 2016 Standard", preferDesktopExperience: false));
    }

    [Fact]
    public void RestoreHealthArguments_PointsDismAtTheEsdIndex()
    {
        string args = RepairImageAdvice.RestoreHealthArguments(@"D:\Sources\install.esd", 2);
        Assert.Equal(
            @"/Online /Cleanup-Image /RestoreHealth /Source:ESD:""D:\Sources\install.esd"":2 /LimitAccess",
            args);
        Assert.True(RepairImageAdvice.DismSucceeded(0));
        Assert.True(RepairImageAdvice.DismSucceeded(3010));
        Assert.False(RepairImageAdvice.DismSucceeded(1));
    }
}
