using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using UpdateExpress.Services;
using UpdateExpress.Services.OemDrivers;
using Xunit;

namespace UpdateExpress.Tests;

public class ScriptButtonAndFixesTests
{
    [Fact]
    public void Generated_script_uses_saved_choices_and_silent_switches()
    {
        var snapshot = SampleSnapshot();
        snapshot.Policy.InstallTime = "18:30";
        snapshot.Policy.SetupProfile = "business";
        snapshot.Schedule.Language = "no";
        snapshot.Schedule.MachineTag = "Lab-PC";
        string script = UnattendedInstallScript.Build(snapshot);

        Assert.Contains("--apply-maintenance", script);
        Assert.Contains("--silent", script);
        Assert.Contains("--finalize-shortcuts", script);
        Assert.Contains("$Scope = 'machine'", script);
        Assert.Contains("--windows-service", script);
        string policyJson = DecodeAssigned(script, "$PolicyJson");
        string scheduleJson = DecodeAssigned(script, "$ScheduleJson");
        Assert.Contains("18:30", policyJson);
        Assert.Contains("business", policyJson);
        Assert.Contains("\"Language\": \"no\"", scheduleJson);
        Assert.Contains("Lab-PC", scheduleJson);
        Assert.DoesNotContain("PME.Agent.PmeService", script);
        Assert.DoesNotContain("Stop-Service", script);
        Assert.DoesNotContain("netsh", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WindowsUpdate\\AU", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("wuauserv", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Unsaved Maintenance edits are not included.", script);
        Assert.Contains("does not change Windows Update policy", script);
    }

    [Fact]
    public void Generated_script_keeps_a_path_with_spaces_as_one_argument()
    {
        string script = UnattendedInstallScript.Build(SampleSnapshot());
        Assert.Contains("ConvertTo-UeQuotedArgument $PSCommandPath", script);
        Assert.Contains("ConvertTo-UeQuotedArgument $ExePath", script);
        Assert.DoesNotContain("'-File', $PSCommandPath", script);
        Assert.DoesNotContain("'0', $ExePath,", script);

        string path = @"C:\Program Files\MicroSystems\Update Express\UpdateExpress.exe";
        string commandPath = @"C:\Users\Public\Update Express install\install.ps1";
        string temp = Path.Combine(Path.GetTempPath(), "ue-quote-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            string generated = Path.Combine(temp, "generated.ps1");
            File.WriteAllText(generated, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            string probe = Path.Combine(temp, "probe.ps1");
            File.WriteAllText(probe, """
                $ErrorActionPreference = 'Stop'
                $tokens = $null; $errors = $null
                $ast = [System.Management.Automation.Language.Parser]::ParseFile('GENERATED', [ref]$tokens, [ref]$errors)
                if ($errors.Count -gt 0) { throw "The script does not parse: $($errors[0].Message)" }
                $definition = $ast.Find({ param($n)
                    $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'ConvertTo-UeQuotedArgument' }, $false)
                if ($null -eq $definition) { throw 'The script has no quoting function.' }
                . ([scriptblock]::Create($definition.Extent.Text))
                Add-Type -TypeDefinition @"
                using System;
                using System.Runtime.InteropServices;
                public static class UeArgv {
                  [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
                  private static extern IntPtr CommandLineToArgvW(string cmd, out int argc);
                  [DllImport("kernel32.dll")]
                  private static extern IntPtr LocalFree(IntPtr h);
                  public static string[] Split(string cmd) {
                    int argc;
                    IntPtr ptr = CommandLineToArgvW(cmd, out argc);
                    if (ptr == IntPtr.Zero) throw new InvalidOperationException("Command line parse failed.");
                    try {
                      var args = new string[argc];
                      for (int i = 0; i < argc; i++)
                        args[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(ptr, i * IntPtr.Size));
                      return args;
                    } finally { LocalFree(ptr); }
                  }
                }
                "@
                $exe = 'EXE_PATH'
                $scriptPath = 'SCRIPT_PATH'
                $quotedExe = ConvertTo-UeQuotedArgument $exe
                $quotedScript = ConvertTo-UeQuotedArgument $scriptPath
                $install = [UeArgv]::Split(('UpdateExpress.exe --apply-maintenance install 0 ' + $quotedExe + ' machine 1 1 1 1 --silent'))
                $relaunch = [UeArgv]::Split(('powershell.exe -NoProfile -ExecutionPolicy Bypass -File ' + $quotedScript + ' -ExePath ' + $quotedExe))
                if ($install.Count -ne 11) { throw "Install argument count was $($install.Count): $($install -join '|')" }
                if ($install[4] -ne $exe) { throw "Install path was split: $($install -join '|')" }
                if ($relaunch[5] -ne $scriptPath) { throw "Script path was split: $($relaunch -join '|')" }
                if ($relaunch[7] -ne $exe) { throw "Relaunch EXE path was split: $($relaunch -join '|')" }
                Write-Output 'one-argument'
                """.Replace("GENERATED", generated.Replace("'", "''"))
                    .Replace("EXE_PATH", path.Replace("'", "''"))
                    .Replace("SCRIPT_PATH", commandPath.Replace("'", "''")),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var start = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", probe })
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            Assert.True(process.WaitForExit(60_000), "PowerShell did not finish.");
            Assert.True(process.ExitCode == 0, $"PowerShell failed ({process.ExitCode}): {error.Result}\n{output}");
            Assert.Contains("one-argument", output);
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void No_user_install_rechecks_the_session_before_install_and_before_an_unattended_restart()
    {
        string installer = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "NoUserWindowsUpdateInstaller.cs"));
        int download = installer.IndexOf("WindowsUpdateReader.DownloadSelected", StringComparison.Ordinal);
        int recheck = installer.IndexOf("ReloadMayContinue(out policy)", download, StringComparison.Ordinal);
        int install = installer.IndexOf("WindowsUpdateReader.InstallSelected", StringComparison.Ordinal);
        int arm = installer.IndexOf("ArmRestartWithoutUi(displayName)", StringComparison.Ordinal);
        Assert.True(download > 0 && recheck > download && install > recheck && arm > install);

        string armBody = installer[installer.IndexOf("internal static void ArmRestartWithoutUi", StringComparison.Ordinal)..];
        Assert.Contains("ReloadMayContinue(out var policy)", armBody);
        Assert.Contains("unattended: true", armBody);
        Assert.Contains("ReloadMayContinue(out policy)", armBody);

        string reboot = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "RebootCoordinator.cs"));
        Assert.Contains("ServiceMayPerformUnattendedRestart", reboot);
        Assert.Contains("InteractiveUserSession.AnyUserLoggedOn()", reboot);
        Assert.Contains("pending.Unattended", reboot);
    }

    [Fact]
    public void Service_may_finish_a_deferred_unattended_restart_only_after_active_hours_when_nobody_is_logged_on()
    {
        var policy = new UpdatePolicy
        {
            SetupCompleted = true,
            InstallWindowsUpdatesWhenNoUserLoggedOn = true
        };
        policy.WindowsAutomation.Enabled = true;
        policy.WindowsAutomation.AutoReboot.Enabled = true;
        policy.WindowsAutomation.AutoReboot.Mode = "outsideActiveHours";
        policy.WindowsAutomation.AutoReboot.ActiveHoursStart = 7;
        policy.WindowsAutomation.AutoReboot.ActiveHoursEnd = 18;

        var pending = new PendingRebootState
        {
            Unattended = true,
            Source = "Critical",
            Reason = "Deferred until outside active hours.",
            EarliestRebootAt = new DateTime(2026, 12, 24, 18, 0, 0)
        };
        var afterHours = new DateTime(2026, 12, 24, 18, 30, 0);
        var duringHours = new DateTime(2026, 12, 24, 12, 0, 0);

        Assert.True(RebootCoordinator.ServiceMayPerformUnattendedRestart(pending, policy, userLoggedOn: false, afterHours));
        Assert.False(RebootCoordinator.ServiceMayPerformUnattendedRestart(pending, policy, userLoggedOn: true, afterHours));
        Assert.False(RebootCoordinator.ServiceMayPerformUnattendedRestart(pending, policy, userLoggedOn: false, duringHours));

        policy.InstallWindowsUpdatesWhenNoUserLoggedOn = false;
        Assert.False(RebootCoordinator.ServiceMayPerformUnattendedRestart(pending, policy, userLoggedOn: false, afterHours));

        policy.InstallWindowsUpdatesWhenNoUserLoggedOn = true;
        pending.Unattended = false;
        Assert.False(RebootCoordinator.ServiceMayPerformUnattendedRestart(pending, policy, userLoggedOn: false, afterHours));
    }

    [Fact]
    public void Script_window_says_saved_values_and_installer_defaults_are_used()
    {
        string english = UnattendedInstallScript.WindowNotes(norwegian: false, windowsServer: true, savedAutoRebootEnabled: false);
        Assert.Contains("saved Maintenance and Settings values", english);
        Assert.Contains("Unsaved Maintenance edits are not included", english);
        Assert.Contains("installer", english);
        Assert.Contains("all users", english);
        Assert.Contains("does not stop N-able PME", english);
        Assert.Contains("automatic restart is not turned on", english);

        string savedOn = UnattendedInstallScript.WindowNotes(norwegian: false, windowsServer: true, savedAutoRebootEnabled: true);
        Assert.Contains("saved choice already turns automatic restart on", savedOn);

        string norwegian = UnattendedInstallScript.WindowNotes(norwegian: true, windowsServer: false, savedAutoRebootEnabled: false);
        Assert.Contains("lagrede verdiene", norwegian);
        Assert.Contains("Ulagrede endringer", norwegian);
        Assert.Contains("installasjonsprogrammets gjeldende standarder", norwegian);
    }

    [Fact]
    public void One_shared_script_button_is_not_repeated_on_each_page()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        Assert.Equal(1, Count(xaml, "x:Name=\"UnattendedScriptButton\""));
        Assert.Contains("Click=\"UnattendedScript_Click\"", xaml);
        string shell = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.Shell.cs"));
        Assert.Contains("_shellPage is \"maintenance\" or \"settings\"", shell);
        Assert.Contains("LoadFromDisk()", shell);
        string settings = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "SettingsView.cs"));
        Assert.DoesNotContain("UnattendedScript", settings);
    }

    [Fact]
    public void No_user_windows_update_setting_defaults_off_and_stays_gated()
    {
        var policy = new UpdatePolicy();
        Assert.False(policy.InstallWindowsUpdatesWhenNoUserLoggedOn);
        policy.SetupCompleted = true;
        policy.WindowsAutomation.Enabled = true;
        Assert.False(NoUserWindowsUpdateInstaller.MayInstall(policy, userLoggedOn: false));

        policy.InstallWindowsUpdatesWhenNoUserLoggedOn = true;
        Assert.True(NoUserWindowsUpdateInstaller.MayInstall(policy, userLoggedOn: false));
        Assert.False(NoUserWindowsUpdateInstaller.MayInstall(policy, userLoggedOn: true));

        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        Assert.Contains("x:Name=\"InstallWindowsUpdatesWhenNoUserLoggedOn\"", xaml);
        Assert.Contains("IsChecked=\"False\"", xaml);

        string service = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "WindowsServiceHost.cs"));
        Assert.Contains("InstallWindowsUpdatesWhenNoUserLoggedOn", service);
        Assert.Contains("NoUserWindowsUpdateInstaller.RunDueAsync", service);
        Assert.Contains("DefenderAutomation.RunDueJobAsync", service);
        string installer = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "NoUserWindowsUpdateInstaller.cs"));
        Assert.DoesNotContain("DriverAutomation", installer);
        Assert.DoesNotContain("ApplicationAutomation", installer);
        Assert.DoesNotContain("AutomaticDrivers", installer);
    }

    [Fact]
    public void Installer_options_offer_the_same_no_user_choice_off_by_default()
    {
        RunSta(() =>
        {
            var english = new InstallationOptionsWindow(false, serverOs: false, serverTestSwitch: false, norwegian: false);
            Assert.False(english.InstallWindowsUpdatesWhenNoUserLoggedOn);
            ClickNamed(english, "Next");
            ClickNamed(english, "Next");
            Assert.Contains(
                "Install Windows updates when no user is logged on",
                CheckBoxLabels(english));

            var norwegian = new InstallationOptionsWindow(false, serverOs: false, serverTestSwitch: false, norwegian: true);
            Assert.False(norwegian.InstallWindowsUpdatesWhenNoUserLoggedOn);
            ClickNamed(norwegian, "Neste");
            ClickNamed(norwegian, "Neste");
            Assert.Contains(
                "Installer Windows-oppdateringer når ingen bruker er pålogget",
                CheckBoxLabels(norwegian));

            var saved = new UpdatePolicy { SetupCompleted = true, InstallWindowsUpdatesWhenNoUserLoggedOn = true };
            var repair = new InstallationOptionsWindow(true, serverOs: false, serverTestSwitch: false, saved, norwegian: false);
            Assert.True(repair.InstallWindowsUpdatesWhenNoUserLoggedOn);
        });

        string setup = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "MaintenanceSetup.cs"));
        Assert.Contains("installWindowsUpdatesWhenNoUserLoggedOn = false", setup);
        Assert.Contains("policy.InstallWindowsUpdatesWhenNoUserLoggedOn = installWindowsUpdatesWhenNoUserLoggedOn", setup);
        string manager = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "InstallationManager.cs"));
        Assert.Contains("dialog.InstallWindowsUpdatesWhenNoUserLoggedOn", manager);
        string silent = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "InstallationManager.cs"));
        Assert.DoesNotContain("InstallWindowsUpdatesWhenNoUserLoggedOn = true", silent);

        var snapshot = SampleSnapshot();
        Assert.False(snapshot.Policy.InstallWindowsUpdatesWhenNoUserLoggedOn);
        string script = UnattendedInstallScript.Build(snapshot);
        Assert.Contains("keeps that choice off unless the saved Maintenance value is on", script);
        Assert.Contains("\"InstallWindowsUpdatesWhenNoUserLoggedOn\": false", DecodeAssigned(script, "$PolicyJson"));

        snapshot.Policy.InstallWindowsUpdatesWhenNoUserLoggedOn = true;
        string savedOn = UnattendedInstallScript.Build(snapshot);
        Assert.Contains("\"InstallWindowsUpdatesWhenNoUserLoggedOn\": true", DecodeAssigned(savedOn, "$PolicyJson"));
    }

    [Fact]
    public void Tray_balloon_for_new_updates_follows_language_and_the_available_updates_notice()
    {
        string tray = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "TrayAgent.cs"));
        int method = tray.IndexOf("private void ShowNotification", StringComparison.Ordinal);
        Assert.True(method > 0);
        string body = tray[method..tray.IndexOf("private void Open", method, StringComparison.Ordinal)];
        Assert.Contains("AppLanguage.IsNorwegian", body);
        Assert.Contains("new updates", body);
        Assert.Contains("nye oppdateringer", body);
        Assert.Contains("ShowAppBalloon", body);
        Assert.DoesNotContain("_tray.ShowBalloonTip", body);
        Assert.Contains("schedule.NotifyAvailableUpdates", tray);
        Assert.Equal(
            "Windows Update Express – nye oppdateringer",
            UiStrings.Norwegian["Windows Update Express – new updates"]);
    }

    [Fact]
    public void Unsigned_oem_package_is_rejected_and_exact_publisher_matching_stays()
    {
        string path = Path.Combine(Path.GetTempPath(), "ue-oem-unsigned-gate-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(path, new byte[1024]);
        try
        {
            Assert.Throws<InvalidOperationException>(() =>
                OemPackageDownload.VerifyPackageSignature(path, "HP", "https://ftp.hp.com/pub/softpaq/package.exe"));
            Assert.False(File.Exists(path));
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }

        var unsigned = PackageAuthenticode.Evaluate(
            new AuthenticodeSignature(false, 0, "", "", "", "", SignaturePresent: false),
            PackageAuthenticode.OemPublishers("HP", "https://ftp.hp.com/x.exe"),
            allowUnsigned: false);
        Assert.False(unsigned.Accepted);
        Assert.True(unsigned.Unsigned);

        var dellSubstring = new AuthenticodeSignature(true, 0, "Dell Backup Tools", "NotDell Software LLC", "Root", "Root", SignaturePresent: true);
        Assert.False(PackageAuthenticode.PublisherMatches(dellSubstring, PackageAuthenticode.OemPublishers("Dell", "https://dl.dell.com/x.exe")));
        var dellExact = new AuthenticodeSignature(true, 0, "Dell Inc.", "Dell Inc.", "Root", "Root", SignaturePresent: true);
        Assert.True(PackageAuthenticode.PublisherMatches(dellExact, PackageAuthenticode.OemPublishers("Dell", "https://dl.dell.com/x.exe")));
    }

    [Fact]
    public void Docs_describe_the_script_button_unsigned_oem_rejection_and_no_user_setting()
    {
        string signatures = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "download-signatures.md"));
        Assert.Contains("unsigned OEM package is rejected", signatures, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Unsigned OEM packages may still be saved", signatures);
        string script = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "unattended-install-script.md"));
        Assert.Contains("--apply-maintenance", script);
        Assert.Contains("--finalize-shortcuts", script);
        Assert.Contains("Unsaved Maintenance edits are not included", script);
        string noUser = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "windows-updates-no-user.md"));
        Assert.Contains("off by default", noUser, StringComparison.OrdinalIgnoreCase);
        string readme = File.ReadAllText(Path.Combine(RepoRoot(), "README.md"));
        Assert.Contains("docs/unattended-install-script.md", readme);
        Assert.Contains("unsigned OEM package is rejected", readme, StringComparison.OrdinalIgnoreCase);
    }

    private static UnattendedInstallSnapshot SampleSnapshot()
    {
        var policy = new UpdatePolicy();
        policy.Normalize();
        return new UnattendedInstallSnapshot
        {
            Policy = policy,
            Schedule = new ReminderSchedule { Language = "en" },
            UhpMonitoringEnabled = true,
            UhpIntervalMinutes = 60,
            Version = "0.7.3.8",
            DownloadUrl = "https://github.com/MicroSystems-One/UpdateExpress/releases/download/v0.7.3.8/UpdateExpress_v0.7.3.8.exe"
        };
    }

    private static string DecodeAssigned(string script, string variable)
    {
        string marker = variable + " = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('";
        int start = script.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, variable);
        start += marker.Length;
        int end = script.IndexOf("'))", start, StringComparison.Ordinal);
        Assert.True(end > start, variable);
        return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(script[start..end]));
    }

    private static int Count(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }
        return count;
    }

    private static void ClickNamed(Window window, string content)
    {
        var button = FindButtons(window).First(b => string.Equals(b.Content as string, content, StringComparison.Ordinal));
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    private static IEnumerable<Button> FindButtons(DependencyObject root)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is Button match) yield return match;
            if (child is DependencyObject element)
            {
                foreach (var deeper in FindButtons(element))
                    yield return deeper;
            }
        }
    }

    private static List<string> CheckBoxLabels(Window window)
    {
        var labels = new List<string>();
        Collect(window);
        return labels;

        void Collect(DependencyObject root)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is CheckBox box && box.Content is string text)
                    labels.Add(text);
                if (child is DependencyObject element)
                    Collect(element);
            }
        }
    }

    private static void RunSta(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        failure?.Throw();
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
