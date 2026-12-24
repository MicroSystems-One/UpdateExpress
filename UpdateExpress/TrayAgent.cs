using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using System.Windows;
using System.Windows.Forms;
using UpdateExpress.Services;
namespace UpdateExpress;

// User-session tray agent. WUA monitoring is read-only. App self-update can download+replace after confirm.
internal sealed class TrayAgent : IDisposable
{
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _open;
    private readonly ToolStripMenuItem _status;
    private readonly ToolStripMenuItem _scanNow;
    private readonly ToolStripMenuItem _checkAppUpdate;
    private readonly ToolStripMenuItem _maintenance;
    private readonly ToolStripMenuItem _exit;
    private readonly System.Threading.Timer _timer;
    private readonly System.Threading.Timer _defenderTimer;
    private readonly System.Threading.Timer _reminderTimer;
    private readonly System.Threading.Timer _rebootNoticeTimer;
    private readonly System.Windows.Threading.Dispatcher _dispatcher;
    private readonly string _baselinePath = Path.Combine(InstallationManager.InstallDir, "monitor-initialized.flag");
    private readonly string _statePath = Path.Combine(InstallationManager.InstallDir, "monitor-state.txt");
    private readonly string _statusPath = Path.Combine(InstallationManager.InstallDir, "monitor-status.json");
    private DateTime _nextScheduled = DateTime.Now.AddMinutes(5);
    private DateTime? _lastSharedNoticeBalloonAt;
    private string? _lastSharedNoticeKey;
    private bool _disposed;
    private int _scanRunning;
    private MonitorMenuState _monitorMenuState = MonitorMenuState.Waiting;
    private DateTime? _monitorCompleted;
    private int _monitorAvailable;

    public TrayAgent()
    {
        _dispatcher = System.Windows.Application.Current.Dispatcher;
        var menu = new ContextMenuStrip();
        _open = new ToolStripMenuItem(null, null, (_, _) => Open());
        menu.Items.Add(_open);
        _scanNow = new ToolStripMenuItem(null, null, (_, _) => StartScan());
        menu.Items.Add(_scanNow);
        _checkAppUpdate = new ToolStripMenuItem(null, null, (_, _) => StartAppUpdateCheck(automatic: false));
        menu.Items.Add(_checkAppUpdate);
        _status = new ToolStripMenuItem { Enabled = false };
        menu.Items.Add(_status);
        menu.Items.Add(new ToolStripSeparator());
        _maintenance = new ToolStripMenuItem(null, null, (_, _) => Open("--maintenance"));
        menu.Items.Add(_maintenance);
        _exit = new ToolStripMenuItem(null, null, (_, _) => _dispatcher.BeginInvoke(new Action(() => System.Windows.Application.Current.Shutdown())));
        menu.Items.Add(_exit);
        menu.Opening += (_, _) => ApplyTrayMenuLanguage();
        ApplyTrayMenuLanguage();
        _tray = new NotifyIcon
        {
            Text = "Update Express – MicroSystems",
            Icon = LoadTrayIcon(),
            Visible = true,
            ContextMenuStrip = menu
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) Open();
        };
        // Avoid an expensive WUA scan during Windows sign-in. Scan after 5 minutes,
        // then on the policy interval (default 6h). Manual scans use the same overlap guard.
        TimeSpan monitorInterval = ResolveMonitorInterval();
        _timer = new System.Threading.Timer(_ =>
        {
            TimeSpan next = ResolveMonitorInterval();
            _nextScheduled = DateTime.Now.Add(next);
            StartScan();
            try { _timer?.Change(next, next); } catch { /* disposed */ }
        }, null, TimeSpan.FromMinutes(5), monitorInterval);
        // Categories 1–3 plus optional drivers/apps: poll often; each job decides whether it is due.
        Action<string, string> balloon = (title, text) => ShowAppBalloon(title, text, ToolTipIcon.Info);
        CriticalAutomation.SetBalloon(balloon);
        DriverAutomation.SetBalloon(balloon);
        ApplicationAutomation.SetBalloon(balloon);
        _defenderTimer = new System.Threading.Timer(_ =>
        {
            _ = DefenderAutomation.RunDueJobAsync();
            _ = CriticalAutomation.RunDueJobAsync(_dispatcher);
            _ = GeneralAutomation.RunDueJobAsync(_dispatcher);
            _ = DriverAutomation.RunDueJobAsync(_dispatcher);
            try { ApplicationAutomation.TryResumeAfterReboot(); }
            catch (Exception ex) { AgentLog.Write("Applications resume poll failed: " + ex.Message); }
            _ = ApplicationAutomation.RunDueJobAsync(_dispatcher);
            try { _dispatcher.BeginInvoke(new Action(() => RebootCoordinator.RunDueJob(allowUiPrompt: true))); }
            catch (Exception ex) { AgentLog.Write("Deferred reboot poll failed: " + ex.Message); }
            try { UpdateUntilCurrent.TryLaunchResume(); }
            catch (Exception ex) { AgentLog.Write("Update-until-current resume poll failed: " + ex.Message); }
            try { _ = UnattendedUntilClear.TryContinueClearingAsync(_dispatcher); }
            catch (Exception ex) { AgentLog.Write("Unattended until-clear continue failed: " + ex.Message); }
            try { UnattendedUntilClear.TryShowPendingResult(_dispatcher); }
            catch (Exception ex) { AgentLog.Write("Unattended until-clear result poll failed: " + ex.Message); }
            try { MaybeBalloonSharedSchedule(); }
            catch (Exception ex) { AgentLog.Write("Shared schedule notice poll failed: " + ex.Message); }
            try
            {
                _ = UpdateExpress.Services.UpdateHealth.UpdateHealthMonitor.RefreshAsync(Array.Empty<string>(), Array.Empty<string>(), false, CancellationToken.None);
                foreach (var notice in UpdateExpress.Services.UpdateHealth.UpdateHealthMonitor.TakePendingNotices())
                    ShowAppBalloon(notice.Title, notice.Text, System.Windows.Forms.ToolTipIcon.Warning);
            }
            catch (Exception ex) { AgentLog.Write("Update health poll failed: " + ex.Message); }
            try { RmmStatusExport.WriteBestEffort("tray-poll"); }
            catch (Exception ex) { AgentLog.Write("RMM status export failed: " + ex.Message); }
        }, null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5));
        // Påminnelse while Main UI is closed (Main owns the timer when open).
        _reminderTimer = new System.Threading.Timer(
            _ =>
            {
                try { MaintenanceReminderHost.CheckFromTray(_dispatcher); }
                catch (Exception ex) { AgentLog.Write("Tray reminder poll failed: " + ex.Message); }
            },
            null,
            TimeSpan.FromSeconds(20),
            TimeSpan.FromSeconds(30));
        // A due restart must reach the user as the Update Express notice before the session-0
        // service falls back to the bare Windows countdown (RebootCoordinator.ServiceGrace),
        // so this cannot wait for the 5-minute poll above.
        _rebootNoticeTimer = new System.Threading.Timer(
            _ =>
            {
                try
                {
                    if (RebootCoordinator.IsPendingDue())
                        _dispatcher.BeginInvoke(new Action(() => RebootCoordinator.RunDueJob(allowUiPrompt: true)));
                }
                catch (Exception ex) { AgentLog.Write("Restart notice poll failed: " + ex.Message); }
            },
            null,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(5));
        WriteMonitorStatus("waiting", 0, 0, null, null);
        try { RmmStatusExport.WriteBestEffort("tray-start", force: true); } catch { /* ignore */ }
        AgentLog.Write($"Tray agent started; WUA monitor every {monitorInterval.TotalHours:0.##}h; Defender+Critical+General+Drivers+Apps+reboot poll every 5m; Påminnelse poll every 30s when Main UI closed.");
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(45));
                if (_disposed) return;
                _ = _dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (_disposed) return;
                        if (ApplicationAutomation.TryResumeAfterReboot())
                            ShowAppBalloon(
                                "Application updates",
                                "Remaining app installs continue after the restart. Approve the administrator prompt.",
                                ToolTipIcon.Info);
                        if (UpdateUntilCurrent.TryLaunchResume())
                            ShowAppBalloon(
                                "Update until current",
                                "The cycle continues after the restart. Approve the administrator prompt.",
                                ToolTipIcon.Info);
                        _ = UnattendedUntilClear.TryContinueClearingAsync(_dispatcher);
                        UnattendedUntilClear.TryShowPendingResult(_dispatcher);
                    }
                    catch (Exception ex) { AgentLog.Write("Post-reboot resume failed: " + ex.Message); }
                }));
            }
            catch (Exception ex) { AgentLog.Write("Post-reboot resume failed: " + ex.Message); }
        });
        // After sign-in / agent start: quiet Update Express self-update check (prompt only if newer).
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(25)).ConfigureAwait(false);
                if (!_disposed) StartAppUpdateCheck(automatic: true);
            }
            catch (Exception ex) { AgentLog.Write("Automatic app update check schedule failed: " + ex.Message); }
        });
    }

    private static TimeSpan ResolveMonitorInterval()
    {
        try
        {
            var policy = UpdatePolicy.Load();
            policy.Normalize();
            int minutes = Math.Max(60, policy.WindowsMonitorIntervalMinutes);
            return TimeSpan.FromMinutes(minutes);
        }
        catch
        {
            return TimeSpan.FromHours(6);
        }
    }

    private void StartScan()
    {
        if (_disposed || Interlocked.CompareExchange(ref _scanRunning, 1, 0) != 0) return;
        SetStatus(MonitorMenuState.Scanning, false);
        WriteMonitorStatus("scanning", 0, 0, null, null);
        _ = Task.Run(async () =>
        {
            try
            {
                // COM WUA is always used on its own STA thread.
                var pending = await WindowsUpdateReader.RunStaAsync(() => WindowsUpdateReader.AdvancedPending());
                var ids = pending.Select(x => string.IsNullOrWhiteSpace(x.UpdateId)
                    ? x.KB + "|" + x.Title : x.UpdateId).Distinct(StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
                bool hasBaseline = File.Exists(_baselinePath);
                var previous = ReadState();
                var fresh = ids.Except(previous, StringComparer.OrdinalIgnoreCase).Count();
                SaveState(ids);
                try { File.WriteAllText(_baselinePath, "initialized"); } catch (Exception ex) { AgentLog.Write("Cannot persist monitoring baseline: " + ex.Message); }
                var completed = DateTime.Now;
                SetStatus(MonitorMenuState.Completed, true, completed, pending.Count);
                WriteMonitorStatus("completed", pending.Count, hasBaseline ? fresh : 0, completed, null,
                    pending.Select(x => $"{x.KB} {x.Title}".Trim()).Take(20).ToArray());
                AgentLog.Write($"Background scan completed: {pending.Count} pending, {fresh} new compared with previous scan.");
                // The first scan establishes a baseline; no surprise balloon on first run.
                if (hasBaseline && fresh > 0)
                    ShowNotification(fresh, pending.Count);
            }
            catch (Exception ex)
            {
                AgentLog.Write("Background WUA scan failed: " + ex);
                SetStatus(MonitorMenuState.Failed, true);
                WriteMonitorStatus("failed", 0, 0, null, ex.Message);
            }
            finally { Interlocked.Exchange(ref _scanRunning, 0); }
        });
    }

    private void StartAppUpdateCheck(bool automatic)
    {
        if (_disposed) return;
        SetAppUpdateMenuEnabled(false);
        AppUpdatePrompt.StartCheck(
            automatic,
            onUpdateInstallRequested: StartAppUpdateInstall,
            balloon: (text, icon) => ShowAppBalloon("Windows Update Express", text, icon));
        // Re-enable menu shortly when not installing; install path keeps it disabled until failure/shutdown.
        if (!automatic)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(1500).ConfigureAwait(false);
                if (!_disposed) SetAppUpdateMenuEnabled(true);
            });
        }
        else
            SetAppUpdateMenuEnabled(true);
    }

    private void StartAppUpdateInstall(AppUpdateCheckResult offer)
    {
        SetAppUpdateMenuEnabled(false);
        // Stages are logged only. A balloon per stage is queued by Windows and keeps
        // appearing after the replacement has already started the new version.
        _ = Task.Run(async () =>
        {
            try
            {
                await AppUpdateInstaller.PrepareAndLaunchAsync(offer, stage =>
                {
                    AgentLog.Write("App update: " + stage);
                }).ConfigureAwait(false);
                // LaunchSelfUpdate shuts down this process on success.
            }
            catch (Exception ex)
            {
                AgentLog.Write("App update install failed: " + ex);
                AppUpdatePrompt.ReleaseCheckLock();
                try
                {
                    await _dispatcher.InvokeAsync(() =>
                    {
                        ShowAppBalloon("Windows Update Express", "Update installation failed.", ToolTipIcon.Error);
                        UiPrompt.Show(
                            AppLanguage.T("Could not install the Windows Update Express update.") + "\n\n" + ex.Message +
                            "\n\n" + AppLanguage.T("The installed version was not changed."),
                            "Windows Update Express",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                    });
                }
                catch (Exception uiEx) { AgentLog.Write("Cannot show update failure UI: " + uiEx.Message); }
                finally
                {
                    SetAppUpdateMenuEnabled(true);
                }
            }
        });
    }

    private static Icon LoadTrayIcon()
    {
        // Prefer the embedded U icon so toast/tray notifications do not reuse a cached M icon.
        try
        {
            var embedded = AppIcon.TryLoadDrawingIcon();
            if (embedded is not null) return embedded;
        }
        catch (Exception ex) { AgentLog.Write("Embedded tray icon load failed: " + ex.Message); }
        try
        {
            string path = Environment.ProcessPath ?? "";
            return Icon.ExtractAssociatedIcon(path) ?? SystemIcons.Application;
        }
        catch { return SystemIcons.Application; }
    }

    private void ShowAppBalloon(string title, string text, ToolTipIcon icon)
    {
        try
        {
            if (_disposed) return;
            title = UiPrompt.NoticeCaption(title);
            if (!MaintenanceNoticeAllowed(title, text, icon)) return;
            _tray.BalloonTipTitle = title;
            _tray.BalloonTipText = text;
            _tray.BalloonTipIcon = icon;
            _tray.ShowBalloonTip(8000);
        }
        catch (Exception ex) { AgentLog.Write("Cannot show app-update balloon: " + ex.Message); }
    }

    /// <summary>
    /// Any interactive user session can see Install-at / unattended schedule notices
    /// published to ProgramData (not only the user who confirmed).
    /// </summary>
    private static bool MaintenanceNoticeAllowed(string title, string text, ToolTipIcon icon)
    {
        var schedule = ReminderSchedule.Load();
        string blob = (title ?? "") + "\n" + (text ?? "");
        if (blob.Contains("Scheduled install", StringComparison.OrdinalIgnoreCase) ||
            blob.Contains("Planlagt installasjon", StringComparison.OrdinalIgnoreCase))
            return schedule.Enabled;
        if (blob.Contains("Update Health", StringComparison.OrdinalIgnoreCase))
        {
            bool fix = blob.Contains("Resolving", StringComparison.OrdinalIgnoreCase) ||
                       blob.Contains("Feilrett", StringComparison.OrdinalIgnoreCase);
            return fix ? schedule.NotifyRemediation : schedule.NotifyKnownIssues;
        }
        if (icon == ToolTipIcon.Error || blob.Contains("failed", StringComparison.OrdinalIgnoreCase) || blob.Contains("feilet", StringComparison.OrdinalIgnoreCase))
        {
            if (blob.Contains("agent", StringComparison.OrdinalIgnoreCase))
                return schedule.NotifyAgentFailures;
            return schedule.NotifyInstallFailures;
        }
        if (blob.Contains("restart", StringComparison.OrdinalIgnoreCase) || blob.Contains("omstart", StringComparison.OrdinalIgnoreCase) || blob.Contains("reboot", StringComparison.OrdinalIgnoreCase))
            return schedule.NotifyRestartRequired;
        return schedule.NotifyAvailableUpdates;
    }

    private void MaybeBalloonSharedSchedule()
    {
        var notice = AutomationStatePaths.LoadSharedScheduleNotice();
        if (notice is null) return;
        // Only toast when approaching or overdue (within 2h before → 6h after).
        if (notice.ScheduledAt > DateTime.Now.AddHours(2)) return;
        if (notice.ScheduledAt < DateTime.Now.AddHours(-6)) return;

        string key = $"{notice.Category}|{notice.ScheduledAt:O}|{notice.PublishedBy}";
        if (string.Equals(_lastSharedNoticeKey, key, StringComparison.Ordinal) &&
            _lastSharedNoticeBalloonAt is DateTime last &&
            DateTime.Now - last < TimeSpan.FromHours(2))
            return;

        bool norwegian = AppLanguage.IsNorwegian;
        string title = norwegian ? "Windows Update Express – Planlagt installasjon" : "Windows Update Express – Scheduled install";
        string text = norwegian
            ? $"{notice.Category}: installasjon kl. {notice.ScheduledAt:dd.MM HH:mm}. {(string.IsNullOrWhiteSpace(notice.Detail) ? "Lagre arbeidet før du går." : notice.Detail)}"
            : $"{notice.Category}: install at {notice.ScheduledAt:dd.MM HH:mm}. {(string.IsNullOrWhiteSpace(notice.Detail) ? "Save your work before you leave." : notice.Detail)}";
        ShowAppBalloon(title, text, ToolTipIcon.Info);
        _lastSharedNoticeKey = key;
        _lastSharedNoticeBalloonAt = DateTime.Now;
    }

    private void SetAppUpdateMenuEnabled(bool enabled)
    {
        try
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed) return;
                _checkAppUpdate.Enabled = enabled;
            }));
        }
        catch (Exception ex) { AgentLog.Write("Cannot update app-update menu state: " + ex.Message); }
    }

    private void WriteMonitorStatus(string state, int pending, int fresh, DateTime? completed, string? error, string[]? updates = null)
    {
        try
        {
            Directory.CreateDirectory(InstallationManager.InstallDir);
            // Keep last completed scan while another scan is running.
            MonitorStatus? previous = MonitorStatus.Read();
            var data = new MonitorStatus
            {
                State = state, Pending = state == "completed" ? pending : previous?.Pending ?? 0,
                New = state == "completed" ? fresh : previous?.New ?? 0,
                LastCompleted = completed ?? previous?.LastCompleted,
                Started = state == "scanning" ? DateTime.Now : null,
                NextScheduled = _nextScheduled,
                Error = error,
                Updates = updates ?? previous?.Updates ?? Array.Empty<string>()
            };
            string temp = _statusPath + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(data));
            File.Move(temp, _statusPath, true);
        }
        catch (Exception ex) { AgentLog.Write("Monitor status write failed: " + ex.Message); }
    }

    private System.Collections.Generic.HashSet<string> ReadState()
    {
        try { return File.Exists(_statePath)
            ? File.ReadAllLines(_statePath).Where(x => !string.IsNullOrWhiteSpace(x)).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase); }
        catch (Exception ex) { AgentLog.Write("Cannot read monitor state: " + ex.Message); return new(StringComparer.OrdinalIgnoreCase); }
    }
    private void SaveState(System.Collections.Generic.HashSet<string> ids)
    {
        try
        {
            Directory.CreateDirectory(InstallationManager.InstallDir);
            string temp = _statePath + ".tmp";
            File.WriteAllLines(temp, ids.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
            File.Move(temp, _statePath, true);
        }
        catch (Exception ex) { AgentLog.Write("Cannot save monitor state: " + ex.Message); }
    }
    private void SetStatus(MonitorMenuState state, bool allowScan, DateTime? completed = null, int available = 0)
    {
        try { _dispatcher.BeginInvoke(new Action(() =>
        {
            if (_disposed) return;
            _monitorMenuState = state;
            _monitorCompleted = completed;
            _monitorAvailable = available;
            ApplyTrayMenuLanguage();
            _scanNow.Enabled = allowScan;
        })); }
        catch (Exception ex) { AgentLog.Write("Cannot update tray status: " + ex.Message); }
    }

    private void ApplyTrayMenuLanguage()
    {
        _open.Text = AppLanguage.T("Open Update Express");
        _scanNow.Text = AppLanguage.T("Check Windows updates");
        _checkAppUpdate.Text = AppLanguage.T("Check Update Express update");
        _status.Text = MonitorStatusText();
        _maintenance.Text = AppLanguage.T("Maintenance");
        _exit.Text = AppLanguage.T("Exit background agent");
    }

    private string MonitorStatusText() => _monitorMenuState switch
    {
        MonitorMenuState.Scanning => AppLanguage.T("Monitoring: searching …"),
        MonitorMenuState.Completed when _monitorCompleted is DateTime completed =>
            AppLanguage.Tf("Last checked: {0} · {1} available", completed.ToString("HH:mm"), _monitorAvailable),
        MonitorMenuState.Failed => AppLanguage.T("Monitoring: search failed (see agent.log)"),
        _ => AppLanguage.T("Monitoring: waiting for first check")
    };
    private void ShowNotification(int fresh, int total)
    {
        try { _dispatcher.BeginInvoke(new Action(() =>
        {
            if (_disposed) return;
            bool norwegian = AppLanguage.IsNorwegian;
            string title = norwegian
                ? "Windows Update Express – nye oppdateringer"
                : "Windows Update Express – new updates";
            string text = norwegian
                ? $"{fresh} nye oppdateringer registrert ({total} totalt). Åpne Windows Update Express for å vurdere dem."
                : $"{fresh} new updates registered ({total} total). Open Windows Update Express to review them.";
            ShowAppBalloon(title, text, ToolTipIcon.Info);
        })); }
        catch (Exception ex) { AgentLog.Write("Cannot show update notification: " + ex.Message); }
    }
    private void Open(string args = "--installed")
    {
        string path = InstallationManager.IsInstalled ? InstallationManager.InstalledExe : (Environment.ProcessPath ?? "");
        try
        {
            // Activate an existing UI instead of spawning multiple windows.
            var current = Process.GetCurrentProcess();
            var existing = Process.GetProcessesByName("UpdateExpress")
                .FirstOrDefault(p => p.Id != current.Id && p.MainWindowHandle != IntPtr.Zero);
            if (existing is not null && args == "--installed")
            {
                ShowWindow(existing.MainWindowHandle, 9); // SW_RESTORE
                SetForegroundWindow(existing.MainWindowHandle);
                existing.Dispose();
                return;
            }
            existing?.Dispose();
            if (File.Exists(path)) Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = true });
            else AgentLog.Write("Cannot open UI; executable missing: " + path);
        }
        catch (Exception ex) { AgentLog.Write("Cannot open UI: " + ex); }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    private enum MonitorMenuState { Waiting, Scanning, Completed, Failed }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
        _defenderTimer.Dispose();
        _reminderTimer.Dispose();
        _rebootNoticeTimer.Dispose();
        AgentLog.Write("Agent stopped.");
        _tray.Visible = false;
        _tray.Dispose();
    }
}
