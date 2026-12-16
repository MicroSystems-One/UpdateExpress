using System.IO;
using System.Text;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class WingetUpgradeFailureTests
{
    [Fact]
    public void All_users_refusal_is_read_from_the_utf16_installer_log()
    {
        string log = Path.Combine(Path.GetTempPath(), "ue-wordcraft-" + Guid.NewGuid().ToString("N") + ".log");
        try
        {
            string body = "Product: WordCraft -- This app is already installed for everyone. Choose Everyone to update it, or pass ALLUSERS=1 to msiexec.";
            File.WriteAllBytes(log, Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(body)).ToArray());
            string output =
                "Installer failed with exit code: 1603\r\n" +
                "Installer log is available at: " + log + "\r\n";

            Assert.True(WingetReader.IsAllUsersScopeMismatch(WingetReader.ExitInstallFailed, output));
            var (state, tip, notice) = WingetReader.DescribeUpgradeFailure(
                WingetReader.ExitInstallFailed, "WordCraft", norwegian: true, output);

            Assert.Equal("Feilet (alle brukere)", state);
            Assert.Contains("alle brukere", tip);
            Assert.Contains("1603", tip);
            Assert.Contains("WordCraft", notice);
        }
        finally
        {
            try { File.Delete(log); } catch { }
        }
    }

    [Fact]
    public void Generic_installer_failure_keeps_the_winget_exit_code()
    {
        string log = Path.Combine(Path.GetTempPath(), "ue-other-" + Guid.NewGuid().ToString("N") + ".log");
        try
        {
            File.WriteAllText(log, "Installation failed. Return value 3.");
            string output = "Installer failed with exit code: 1603\r\nInstaller log is available at: " + log;
            Assert.False(WingetReader.IsAllUsersScopeMismatch(WingetReader.ExitInstallFailed, output));
            var (state, tip, _) = WingetReader.DescribeUpgradeFailure(WingetReader.ExitInstallFailed, "Other", false, output);
            Assert.Equal("Failed (exit " + WingetReader.ExitInstallFailed + ")", state);
            Assert.Null(tip);
        }
        finally
        {
            try { File.Delete(log); } catch { }
        }
    }

    [Fact]
    public void Cancelled_administrator_prompt_is_named()
    {
        var (state, tip, _) = WingetReader.DescribeUpgradeFailure(
            1223, "WordCraft", norwegian: false, WingetReader.AdministratorApprovalCancelled, adminAttempted: true);
        Assert.Equal("Failed (administrator cancelled)", state);
        Assert.Contains("cancelled", tip, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Elevated_command_uses_machine_scope_allusers_and_rejects_an_unsafe_id()
    {
        string args = WingetReader.BuildElevatedUpgradeArguments(
            @"C:\Users\DEV\AppData\Local\Microsoft\WindowsApps\winget.exe",
            "ArtCraft.WordCraft",
            @"C:\Users\DEV\AppData\Local\Temp\UpdateExpress-winget-test.log");
        Assert.Contains("--scope machine", args);
        Assert.Contains("--custom " + WingetReader.MsiAllUsersCustom, args);
        Assert.Contains("ArtCraft.WordCraft", args);

        string withoutCustom = WingetReader.BuildElevatedUpgradeArguments(
            @"C:\Users\DEV\AppData\Local\Microsoft\WindowsApps\winget.exe",
            "ArtCraft.WordCraft",
            @"C:\Users\DEV\AppData\Local\Temp\UpdateExpress-winget-test.log",
            passMsiAllUsers: false);
        Assert.DoesNotContain("--custom", withoutCustom);

        Assert.Throws<ArgumentException>(() => WingetReader.BuildElevatedUpgradeArguments(
            "winget", "ArtCraft.WordCraft & calc", @"C:\Temp\out.log"));
    }

    [Fact]
    public void All_users_tip_after_admin_does_not_demand_uninstall_first()
    {
        string body = "Product: WordCraft -- This app is already installed for everyone. Choose Everyone to update it, or pass ALLUSERS=1 to msiexec.";
        string output = "Installer failed with exit code: 1603\r\n" + body;
        var (_, tip, notice) = WingetReader.DescribeUpgradeFailure(
            WingetReader.ExitInstallFailed, "WordCraft", norwegian: false, output, adminAttempted: true);
        Assert.Contains("ALLUSERS=1", tip);
        Assert.DoesNotContain("Uninstall the Program Files copy", tip, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ALLUSERS=1", notice);
    }

    [Fact]
    public void Choose_Everyone_phrase_counts_as_all_users_mismatch()
    {
        Assert.True(WingetReader.LogIndicatesAllUsersScopeMismatch(
            "Choose Everyone to update it, or pass ALLUSERS=1 to msiexec."));
    }
}
