using System.IO;
using System.Text;
using UpdateExpress;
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
            Assert.Contains(WingetReader.ExitInstallFailed.ToString(), tip);
            Assert.Contains("Installer failed with exit code: 1603", tip);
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

    [Fact]
    public void Machine_scope_miss_matches_windows_terminal_update_not_applicable()
    {
        string output = "No available upgrade found.\r\nNo newer package versions are available from the configured sources.\r\n";
        Assert.True(WingetReader.IsMachineScopeMiss(WingetReader.ExitUpdateNotApplicable, output));
        Assert.True(WingetReader.IsMachineScopeMiss(WingetReader.ExitNoApplicationsFound, "No installed package found matching input criteria."));
        Assert.False(WingetReader.IsMachineScopeMiss(0, output));
        Assert.False(WingetReader.IsMachineScopeMiss(WingetReader.ExitInstallFailed, "Installer failed with exit code: 1603"));
    }

    [Fact]
    public void Update_not_applicable_describes_user_scope_and_keeps_winget_output()
    {
        string output = "No available upgrade found.\r\nNo newer package versions are available from the configured sources.";
        var (state, tip, notice) = WingetReader.DescribeUpgradeFailure(
            WingetReader.ExitUpdateNotApplicable, "Microsoft Windows Terminal", norwegian: false, output);
        Assert.Equal("Failed (user scope)", state);
        Assert.Contains("whole PC", tip);
        Assert.Contains("WinGet", tip);
        Assert.Contains("machine scope", tip);
        Assert.Contains("Microsoft Store", tip);
        Assert.Contains("No available upgrade found", tip);
        Assert.Contains("Microsoft Windows Terminal", notice);
        Assert.Contains("without machine scope", notice);

        var (_, tipNo, noticeNo) = WingetReader.DescribeUpgradeFailure(
            WingetReader.ExitUpdateNotApplicable, "Microsoft Windows Terminal", norwegian: true, output);
        Assert.Contains("hele PC-en", tipNo);
        Assert.Contains("WinGet", tipNo);
        Assert.Contains("maskinomfang", tipNo);
        Assert.Contains("Microsoft Store", tipNo);
        Assert.Contains("uten maskinomfang", noticeNo);
    }

    [Fact]
    public void Later_retry_failure_is_not_labelled_user_scope_from_earlier_machine_miss_text()
    {
        string machineMiss = "No available upgrade found.\r\nNo newer package versions are available from the configured sources.";
        string retryFailure = "Installer failed with exit code: 0x80070005\r\nDownload request failed.";
        string combined = machineMiss + "\r\n" + retryFailure;

        Assert.False(WingetReader.IsMachineScopeMiss(WingetReader.ExitInstallFailed, combined));

        var (state, tip, notice) = WingetReader.DescribeUpgradeFailure(
            WingetReader.ExitInstallFailed,
            "Microsoft Windows Terminal",
            norwegian: false,
            combined,
            classificationOutput: retryFailure);

        Assert.Equal("Failed (exit " + WingetReader.ExitInstallFailed + ")", state);
        Assert.DoesNotContain("Failed (user scope)", state);
        Assert.DoesNotContain("0x8A15002B", tip);
        Assert.Contains(WingetReader.ExitInstallFailed.ToString(), tip);
        Assert.Contains("No available upgrade found", tip);
        Assert.Contains("Download request failed", tip);
        Assert.Null(notice);
    }

    [Fact]
    public void Interactive_failure_stays_open_while_unattended_helper_still_auto_closes()
    {
        Assert.False(InstallationManagerWindow.ShouldAutoCloseAfterFinish(failed: 1, unattended: false));
        Assert.True(InstallationManagerWindow.ShouldAutoCloseAfterFinish(failed: 0, unattended: false));
        Assert.True(InstallationManagerWindow.ShouldAutoCloseAfterFinish(failed: 1, unattended: true));
        Assert.True(InstallationManagerWindow.ShouldAutoCloseAfterFinish(failed: 0, unattended: true));
    }

    [Fact]
    public void Upgrade_arguments_omit_machine_scope_on_user_retry()
    {
        var machine = WingetReader.BuildUpgradeArguments("Microsoft.WindowsTerminal", machineScope: true, passMsiAllUsers: false);
        Assert.Contains("--scope", machine);
        Assert.Contains("machine", machine);

        var user = WingetReader.BuildUpgradeArguments("Microsoft.WindowsTerminal", machineScope: false, passMsiAllUsers: false);
        Assert.DoesNotContain("--scope", user);
        Assert.Contains("Microsoft.WindowsTerminal", user);
    }
}
