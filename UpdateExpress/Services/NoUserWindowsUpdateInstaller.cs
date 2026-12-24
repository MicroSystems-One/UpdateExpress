using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UpdateExpress.Models;

namespace UpdateExpress.Services;

/// <summary>
/// Session-0 Windows Update install while nobody is logged on.
/// Runs only when the saved Maintenance choice is on. Drivers and WinGet stay with the tray agent.
/// </summary>
internal static class NoUserWindowsUpdateInstaller
{
    private static int _running;

    internal static bool MayInstall(UpdatePolicy policy, bool userLoggedOn) =>
        policy.SetupCompleted
        && policy.InstallWindowsUpdatesWhenNoUserLoggedOn
        && !userLoggedOn
        && policy.WindowsAutomation.Enabled;

    internal static async Task RunDueAsync()
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) return;
        try
        {
            var policy = UpdatePolicy.Load();
            policy.Normalize();
            bool loggedOn = InteractiveUserSession.AnyUserLoggedOn();
            if (!MayInstall(policy, loggedOn))
            {
                if (!policy.InstallWindowsUpdatesWhenNoUserLoggedOn || loggedOn)
                    return;
                AgentLog.WriteInstall("Service Windows Update skipped: setup incomplete or scheduled maintenance off.");
                return;
            }

            AgentLog.WriteInstall("Service Windows Update: no user is logged on and the saved choice allows install.");
            await RunCategoryAsync(policy, "critical", "Critical", UpdateCategoryRules.IsCriticalSoftware, weekly: false, minInterval: 60)
                .ConfigureAwait(false);
            policy = UpdatePolicy.Load();
            policy.Normalize();
            if (!MayInstall(policy, InteractiveUserSession.AnyUserLoggedOn())) return;
            await RunCategoryAsync(policy, "general", "General", UpdateCategoryRules.IsGeneralSoftware, weekly: true, minInterval: 1440)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AgentLog.WriteInstall("Service Windows Update failed: " + ex.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    private static async Task RunCategoryAsync(
        UpdatePolicy policy,
        string category,
        string displayName,
        Func<UpdateEntry, bool> filter,
        bool weekly,
        int minInterval)
    {
        var cat = category == "general" ? policy.WindowsAutomation.General : policy.WindowsAutomation.Critical;
        if (!cat.Enabled || string.Equals(cat.Mode, "off", StringComparison.OrdinalIgnoreCase))
        {
            WindowsAutomationStatus.WriteCategory(category, "Disabled", displayName + " automation is turned off in policy.", null);
            return;
        }

        string preferred = AutomationSchedule.PreferredOrDefault(cat.PreferredInstallTime);
        var status = WindowsAutomationStatus.Load();
        var entry = category == "general" ? status.General : status.Critical;
        DateTime nextDue = entry.NextDue ?? DateTime.Now;
        if (entry.LastRun is DateTime last && entry.NextDue is null)
            nextDue = last.AddMinutes(Math.Max(minInterval, cat.IntervalMinutes));
        if (DateTime.Now < nextDue && entry.LastRun is not null)
            return;

        int mask = MaintenanceSetup.ClampMask(policy.InstallDaysMask);
        string windowTime = MaintenanceSetup.NormalizeTime(
            string.IsNullOrWhiteSpace(policy.InstallTime) ? preferred : policy.InstallTime,
            preferred);
        if (mask != 0 && !MaintenanceSetup.IsWithinInstallWindow(mask, windowTime, DateTime.Now))
        {
            DateTime? when = MaintenanceSetup.NextInstallOccurrence(mask, windowTime, DateTime.Now);
            WindowsAutomationStatus.WriteCategory(
                category,
                "Scheduled",
                when is DateTime at
                    ? $"No user is logged on. {displayName} install waits for {at:dd.MM HH:mm}."
                    : $"No user is logged on. {displayName} install waits for the installation window.",
                when);
            return;
        }

        List<UpdateEntry> pending;
        try
        {
            pending = await WindowsUpdateReader.RunStaAsync(() => WindowsUpdateReader.AdvancedPending(false, false))
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            WindowsAutomationStatus.WriteCategory(category, "Failed", "Scan failed: " + ex.Message, DateTime.Now.AddHours(1));
            AgentLog.WriteInstall($"{displayName} service scan failed: " + ex.Message);
            return;
        }

        var matches = pending.Where(filter).ToList();
        var blocked = new List<string>();
        matches = UpdateCompatibility.WithoutBlocked(matches, blocked);
        matches = matches.Where(UpdateHealth.UpdateHealthMonitor.Allows).ToList();
        if (matches.Count == 0)
        {
            WindowsAutomationStatus.WriteCategory(
                category, "None pending", "No matching Windows updates pending while no user is logged on.",
                DateTime.Now.AddMinutes(Math.Max(minInterval, cat.IntervalMinutes)));
            return;
        }

        try
        {
            await WindowsUpdateReader.RunStaAsync(() =>
                    WindowsUpdateReader.DownloadSelected(
                        matches.Select(m => m.UpdateId).ToList(),
                        msg => AgentLog.WriteInstall($"{displayName} service: " + msg)))
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AgentLog.WriteInstall($"{displayName} service download failed: " + ex.Message);
        }

        // Scan and download can take a long time. Reload the saved choice and the session
        // immediately before installation. A sign-in or a turned-off setting stops the install.
        if (!ReloadMayContinue(out policy))
        {
            WindowsAutomationStatus.WriteCategory(
                category,
                "Skipped",
                $"{displayName} install stopped because a user signed in or the saved no-user choice changed.",
                DateTime.Now.AddMinutes(Math.Max(minInterval, cat.IntervalMinutes)));
            return;
        }

        List<UpdateEntry> results;
        try
        {
            results = await WindowsUpdateReader.RunStaAsync(() =>
                    WindowsUpdateReader.InstallSelected(matches, msg => AgentLog.WriteInstall($"{displayName} service: " + msg)))
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            WindowsAutomationStatus.WriteCategory(category, "Failed", ex.Message, DateTime.Now.AddHours(1));
            AgentLog.WriteInstall($"{displayName} service install failed: " + ex.Message);
            return;
        }

        int ok = results.Count(r => r.Status is "Installert" or "Already up to date");
        bool rebootHint = results.Any(r => (r.Source ?? "").Contains("Restart", StringComparison.OrdinalIgnoreCase));
        WindowsAutomationStatus.WriteCategory(
            category,
            rebootHint ? "Installed (restart needed)" : "Installed",
            $"{ok}/{results.Count} completed while no user was logged on.",
            DateTime.Now.AddMinutes(Math.Max(minInterval, cat.IntervalMinutes)));
        AgentLog.WriteInstall($"{displayName} service install finished: {ok}/{results.Count}.");
        if (rebootHint)
            ArmRestartWithoutUi(displayName);
    }

    /// <summary>
    /// Reload the saved policy and the logged-on session. False when unattended work must stop.
    /// </summary>
    internal static bool ReloadMayContinue(out UpdatePolicy policy)
    {
        policy = UpdatePolicy.Load();
        policy.Normalize();
        bool loggedOn = InteractiveUserSession.AnyUserLoggedOn();
        if (MayInstall(policy, loggedOn)) return true;
        AgentLog.WriteInstall(loggedOn
            ? "Service Windows Update stopped: a user is logged on."
            : "Service Windows Update stopped: the saved no-user choice is off or maintenance is not ready.");
        return false;
    }

    /// <summary>
    /// Follows the saved restart choice. Confirm mode waits for a later signed-in user.
    /// Automatic restart is not turned on here.
    /// </summary>
    internal static void ArmRestartWithoutUi(string source)
    {
        if (!ReloadMayContinue(out var policy))
        {
            AgentLog.WriteInstall($"{source}: unattended restart not started; a user is logged on or the saved choice is off.");
            return;
        }

        var reboot = policy.WindowsAutomation.AutoReboot;
        if (!reboot.Enabled)
        {
            AgentLog.WriteInstall($"{source}: restart may be required; auto-reboot is disabled.");
            return;
        }

        string mode = (reboot.Mode ?? "confirm").Trim();
        if (mode.Equals("outsideActiveHours", StringComparison.OrdinalIgnoreCase))
        {
            if (RebootCoordinator.IsInsideActiveHours(reboot, DateTime.Now))
            {
                var when = RebootCoordinator.NextOutsideActiveHours(reboot, DateTime.Now);
                RebootCoordinator.SchedulePending(
                    source,
                    when,
                    "Deferred until outside active hours.",
                    unattended: true);
                return;
            }

            if (!ReloadMayContinue(out policy))
            {
                AgentLog.WriteInstall($"{source}: unattended restart not started; a user is logged on or the saved choice is off.");
                return;
            }

            reboot = policy.WindowsAutomation.AutoReboot;
            RebootCoordinator.StartCountdownReboot(
                source,
                reboot.CountdownSeconds,
                "Windows Update Express: restart after updates. Save your work.",
                showUi: false);
            return;
        }

        RebootCoordinator.SchedulePending(
            source,
            DateTime.Now,
            "Restart required; waiting for a signed-in user to confirm.");
    }
}
