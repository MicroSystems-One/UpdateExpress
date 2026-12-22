using System.Diagnostics;
using System.IO;
using System.Reflection;
using UpdateExpress;
using Xunit;

namespace UpdateExpress.Tests;

public class ToastHeaderTests
{
    [Fact]
    public void Toast_header_file_description_is_windows_update_express()
    {
        string csproj = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "UpdateExpress.csproj"));
        Assert.Contains("<AssemblyTitle>Windows Update Express</AssemblyTitle>", csproj);
        Assert.Contains("<AssemblyName>UpdateExpress</AssemblyName>", csproj);
        Assert.Contains("<Product>Update Express</Product>", csproj);

        var assembly = typeof(ProductVersion).Assembly;
        Assert.Equal(
            "Windows Update Express",
            assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title);

        string location = assembly.Location;
        Assert.False(string.IsNullOrWhiteSpace(location));
        Assert.Equal("Windows Update Express", FileVersionInfo.GetVersionInfo(location).FileDescription);

        string? exe = Path.Combine(Path.GetDirectoryName(location)!, "UpdateExpress.exe");
        if (File.Exists(exe))
            Assert.Equal("Windows Update Express", FileVersionInfo.GetVersionInfo(exe).FileDescription);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }
}
