using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UpdateExpress.Models;
namespace UpdateExpress.Services;
public sealed class AppUpdate(string name, string id, string installed, string available)
{
 public string Name { get; } = name; public string Id { get; } = id; public string Installed { get; } = installed; public string Available { get; } = available; public bool IsSelected { get; set; }
 public string KB => "";
 public string VersionSummary => $"{Installed} → {Available}";
 public string VersionDetails => $"Installed: {Installed} | Available: {Available}";
 public string Status => AppLanguage.ForLanguage("Available", Models.HistoryStatusDisplay.NorwegianUi ? "no" : "en");
 public string Date => "";
 public string ErrorCode => "";
 public string DisplayName => Id.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) && !Name.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase) ? "Microsoft " + Name : Name;
 // WinGet upgrade does not provide a reliable security severity level → display as Unrated.
 public string Priority => "Unrated";
 public string PriorityDisplay
 {
  get
  {
   var g = PriorityGrade.ForApplication();
   return AppLanguage.ForLanguage(g.Display, Models.HistoryStatusDisplay.NorwegianUi ? "no" : "en");
  }
 }
 public string PriorityColorHex
 {
  get { var g = PriorityGrade.ForApplication(); return g.ColorHex; }
 }
 public string PriorityExplanation =>
  "WinGet reports an available application version but does not provide verified security severity. Shown as Unrated, not a recommendation to skip the update.";
 public bool AutoUpdate { get; set; }
 public bool ShowVerification { get; set; }
 public string VerificationLabel { get; set; } = "";
 public string VerificationColorHex { get; set; } = "#107C10";
 public string VerificationTooltip { get; set; } = "";
 public List<string> VerificationChecks { get; set; } = new();
 public string VerificationSource { get; set; } = "";
 public DateTimeOffset? VerifiedAt { get; set; }
}
public sealed record WingetScanResult(List<AppUpdate> Updates, string Raw, string Message);
/// <summary>Result of a WinGet upgrade, including whether an elevated all-users retry was used.</summary>
/// <param name="ClassificationOutput">Output of the final attempt, used to classify a failure. <see cref="Output"/> may also include earlier attempts for diagnostics.</param>
public readonly record struct WingetUpgradeResult(int ExitCode, string Output, bool AdminAttempted, string ClassificationOutput = "")
{
    /// <summary>Final-attempt output for failure classification; falls back to <see cref="Output"/>.</summary>
    public string OutputForClassification =>
        string.IsNullOrWhiteSpace(ClassificationOutput) ? Output : ClassificationOutput;
}
public static class WingetReader
{
    // Winget is run only in read mode. The table format varies with winget version and locale;
    // the original output is always preserved for auditing.
    public static async Task<WingetScanResult> ScanAsync()
    {
        var start = new ProcessStartInfo("winget", "upgrade --accept-source-agreements --disable-interactivity")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        using var process = new Process { StartInfo = start };
        if (!process.Start()) throw new InvalidOperationException("WinGet could not start.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { try { process.Kill(entireProcessTree: true); } catch { } throw new TimeoutException("WinGet timed out after 90 seconds."); }
        var output = await outputTask;
        var error = await errorTask;
        var raw = output + Environment.NewLine + error;
        var updates = UpdateCompatibility.KeepApplicableApps(ParseTable(output), UpdateCompatibility.Current(), logRejections: true).Updates;
        var message = process.ExitCode == 0
            ? $"WinGet found {updates.Count} available updates."
            : $"WinGet exited with code {process.ExitCode}; results may be incomplete.";
        return new(updates, raw, message);
    }
    /// <summary>MSI property that upgrades the machine-wide (Program Files) product copy.</summary>
    public const string MsiAllUsersCustom = "ALLUSERS=1";

    public static async Task<(int ExitCode, string Output)> UpgradeAsync(
        string packageId,
        CancellationToken cancellationToken,
        bool machineScope = true,
        bool passMsiAllUsers = false)
    {
        ValidatePackageId(packageId);
        var psi = new ProcessStartInfo("winget") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        // Automated/scheduled installs default to machine scope (all users) — never offer per-user.
        foreach (var arg in BuildUpgradeArguments(packageId, machineScope, passMsiAllUsers))
            psi.ArgumentList.Add(arg);
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("WinGet could not start.");
        var outputTask = proc.StandardOutput.ReadToEndAsync(); var errorTask = proc.StandardError.ReadToEndAsync();
        try { await proc.WaitForExitAsync(cancellationToken); }
        catch (OperationCanceledException) { try { proc.Kill(entireProcessTree: true); } catch { } throw; }
        return (proc.ExitCode, (await outputTask) + Environment.NewLine + (await errorTask));
    }

    /// <summary>
    /// Runs the machine-scope upgrade. When the MSI refuses because the app is already installed
    /// for everyone, retries with <c>--custom ALLUSERS=1</c> (elevating when this process is not admin)
    /// so the Program Files copy is upgraded in place — no uninstall required.
    /// </summary>
    public static async Task<WingetUpgradeResult> UpgradeWithAllUsersRetryAsync(
        string packageId,
        CancellationToken cancellationToken,
        Action? beforeElevatedRetry = null)
    {
        var (code, output) = await UpgradeAsync(packageId, cancellationToken, machineScope: true, passMsiAllUsers: false);
        string classificationOutput = output;
        // Store/MSIX packages (Windows Terminal and similar) are user-scope only. winget upgrade
        // --scope machine then returns UPDATE_NOT_APPLICABLE even though a scan listed an upgrade.
        if (IsMachineScopeMiss(code, output))
        {
            var (codeUser, outputUser) = await UpgradeAsync(
                packageId, cancellationToken, machineScope: false, passMsiAllUsers: false);
            classificationOutput = outputUser;
            output = CombineUpgradeOutput(output, outputUser);
            code = codeUser;
        }
        if (code == 0 || IndicatesOsRebootRequired(code, classificationOutput) || !IsAllUsersScopeMismatch(code, classificationOutput))
            return new WingetUpgradeResult(code, output, ElevationHelper.IsElevated, classificationOutput);

        // Scope mismatch: MSI needs ALLUSERS=1 against the existing machine install.
        if (ElevationHelper.IsElevated)
        {
            var (codeAdmin, outputAdmin) = await UpgradeAsync(
                packageId, cancellationToken, machineScope: true, passMsiAllUsers: true);
            string combinedAdmin = string.IsNullOrWhiteSpace(outputAdmin)
                ? output
                : output + Environment.NewLine + outputAdmin;
            string classifiedAdmin = string.IsNullOrWhiteSpace(outputAdmin) ? classificationOutput : outputAdmin;
            return new WingetUpgradeResult(codeAdmin, combinedAdmin, true, classifiedAdmin);
        }

        beforeElevatedRetry?.Invoke();
        var (code2, output2) = await UpgradeElevatedAsync(packageId, cancellationToken, passMsiAllUsers: true);
        if (code2 == 0 || IndicatesOsRebootRequired(code2, output2) || IsAdministratorApprovalCancelled(output2))
            return new WingetUpgradeResult(code2, output2, true, output2);
        string combined = string.IsNullOrWhiteSpace(output2) ? output : output + Environment.NewLine + output2;
        string classified = string.IsNullOrWhiteSpace(output2) ? classificationOutput : output2;
        return new WingetUpgradeResult(code2, combined, true, classified);
    }

    /// <summary>Shown when the user dismisses the administrator prompt for an all-users upgrade.</summary>
    public const string AdministratorApprovalCancelled = "Update Express: administrator approval was cancelled.";

    public static bool IsAdministratorApprovalCancelled(string? output) =>
        output?.Contains(AdministratorApprovalCancelled, StringComparison.Ordinal) == true;

    /// <summary>winget APPINSTALLER_CLI_ERROR_INSTALL_FAILED (0x8A150006). The installer itself returned a failure, often MSI 1603.</summary>
    public const int ExitInstallFailed = unchecked((int)0x8A150006); // -1978335226
    /// <summary>winget APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND (0x8A150014).</summary>
    public const int ExitNoApplicationsFound = unchecked((int)0x8A150014); // -1978335212
    /// <summary>winget APPINSTALLER_CLI_ERROR_UPDATE_NOT_APPLICABLE (0x8A15002B).</summary>
    public const int ExitUpdateNotApplicable = unchecked((int)0x8A15002B); // -1978335189
    /// <summary>winget APPINSTALLER_CLI_ERROR_UPDATE_INSTALL_TECHNOLOGY_MISMATCH (0x8A15008E).</summary>
    public const int ExitInstallTechnologyMismatch = unchecked((int)0x8A15008E); // -1978335090
    /// <summary>Win32 ERROR_SUCCESS_REBOOT_REQUIRED.</summary>
    public const int ExitRebootRequiredWin32 = 3010;
    /// <summary>winget APPINSTALLER_CLI_ERROR_INSTALL_REBOOT_REQUIRED (0x8A150109).</summary>
    public const int ExitInstallRebootRequired = unchecked((int)0x8A150109); // -1978334967

    public static bool IsInstallTechnologyMismatch(int exitCode) => exitCode == ExitInstallTechnologyMismatch;

    /// <summary>
    /// True when winget signals an OS restart is required before remaining upgrades can continue.
    /// Ignores "restart the application" style messages.
    /// </summary>
    public static bool IndicatesOsRebootRequired(int exitCode, string? output)
    {
        if (exitCode == ExitRebootRequiredWin32 || exitCode == ExitInstallRebootRequired)
            return true;

        if (string.IsNullOrWhiteSpace(output))
            return false;

        // Reject app-only restart hints before OS reboot phrases.
        string text = output;
        if (Regex.IsMatch(text, @"(?i)restart (the )?application") &&
            !Regex.IsMatch(text, @"(?i)restart (your )?(computer|pc|system)|system restart|reboot (your )?(computer|pc|system)|omstart av (datamaskin|system)|start(e)? (PC|datamaskinen) p[aå] nytt"))
            return false;

        return Regex.IsMatch(
            text,
            @"(?i)(a (system )?restart is required|restart (your )?(computer|pc|system)|reboot (your )?(computer|pc|system)|you must restart|omstart (av )?(datamaskin|system|pc)|start(e)? (PC-?en|datamaskinen) p[aå] nytt)");
    }

    /// <summary>
    /// Status label + tooltip/notice for a failed winget upgrade.
    /// Known codes get a clear EN/NO hint; others keep the raw exit code.
    /// When <paramref name="output"/> includes the installer log, an all-users scope refusal
    /// replaces the raw WinGet code.
    /// </summary>
    public static (string State, string? Tip, string? Notice) DescribeUpgradeFailure(
        int exitCode, string packageLabel, bool norwegian, string? output = null, bool adminAttempted = false, string? classificationOutput = null)
    {
        // Combined diagnostics may include an earlier machine-scope miss. Classify
        // from the final attempt only so a later download/installer error is not
        // labelled Failed (user scope) / 0x8A15002B.
        string? classifyFrom = classificationOutput ?? output;
        if (IsAdministratorApprovalCancelled(classifyFrom) || IsAdministratorApprovalCancelled(output))
        {
            string state = norwegian ? "Feilet (administrator avbrutt)" : "Failed (administrator cancelled)";
            string tip = norwegian
                ? "Oppdateringen for alle brukere krever administrator. Forespørselen ble avbrutt, så pakken ble ikke oppdatert."
                : "Updating the all-users copy needs administrator approval. The request was cancelled, so the package was not updated.";
            string notice = norwegian
                ? $"{packageLabel}: administrator ble avbrutt — den felles installasjonen er uendret."
                : $"{packageLabel}: administrator approval was cancelled — the all-users copy is unchanged.";
            return (state, tip, notice);
        }

        if (IsAllUsersScopeMismatch(exitCode, classifyFrom))
        {
            string state = norwegian ? "Feilet (alle brukere)" : "Failed (all users)";
            string tip = adminAttempted
                ? (norwegian
                    ? "Appen er allerede installert for alle brukere. Oppgradering med administrator, maskinomfang og ALLUSERS=1 stoppet likevel (MSI 1603). Lukk appen hvis den kjører, eller prøv igjen etter omstart. Avinstaller bare hvis oppdateringen fortsatt feiler."
                    : "This app is already installed for all users. Upgrade with administrator, machine scope and ALLUSERS=1 still stopped (MSI 1603). Close the app if it is running, or retry after a restart. Uninstall only if the update keeps failing.")
                : (norwegian
                    ? "Appen er allerede installert for alle brukere. MSI stoppet med 1603 fordi oppgraderingen manglet ALLUSERS=1. Godta administrator — Update Express prøver på nytt mot Program Files-kopien uten å avinstallere."
                    : "This app is already installed for all users. MSI stopped with 1603 because the upgrade lacked ALLUSERS=1. Approve administrator — Update Express retries against the Program Files copy without uninstalling.");
            string notice = norwegian
                ? $"{packageLabel}: allerede installert for alle brukere — oppdaterer Program Files-kopien (ALLUSERS=1)."
                : $"{packageLabel}: already installed for all users — updating the Program Files copy (ALLUSERS=1).";
            return (state, tip, notice);
        }

        if (IsInstallTechnologyMismatch(exitCode))
        {
            string state = norwegian ? "Feilet (teknologi-mismatch)" : "Failed (tech mismatch)";
            string tip = norwegian
                ? "WinGet exit -1978335090 (0x8A15008E): pakken er installert via en annen kanal (f.eks. Microsoft Store eller MSI) enn den WinGet vil oppgradere. Avinstaller og installer på nytt via winget, eller oppgrader i Store."
                : "WinGet exit -1978335090 (0x8A15008E): package was installed via another channel (e.g. Microsoft Store or MSI) than the one WinGet uses to upgrade. Reinstall via winget, or upgrade in the Store.";
            string notice = norwegian
                ? $"{packageLabel}: installert via annen kanal — reinstaller via winget eller oppgrader i Store."
                : $"{packageLabel}: installed via another channel — reinstall via winget or upgrade in the Store.";
            return (state, tip, notice);
        }

        if (IsMachineScopeMiss(exitCode, classifyFrom))
        {
            string lang = norwegian ? "no" : "en";
            string state = AppLanguage.ForLanguage("Failed (user scope)", lang);
            string tip = AppLanguage.ForLanguage(
                "The upgrade looked for an install for the whole PC, but this app is installed only for your user account. Apps like Windows Terminal often come from the Microsoft Store as Store/MSIX packages (Store apps that are usually installed per user).\n\nWinGet (Microsoft's command line for app updates) was first tried with machine scope (installation for the whole PC). Update Express then retries without machine scope, for your signed-in user.\n\nIf it still fails: open Microsoft Store and upgrade there, or upgrade with WinGet for your user (not for the whole PC).",
                lang);
            if (!string.IsNullOrWhiteSpace(output))
                tip += "\n\n" + output.Trim();
            string notice = AppLanguage.FormatLanguage(
                "{0}: Store/MSIX app for your user — retrying the upgrade without machine scope.",
                lang,
                packageLabel);
            return (state, tip, notice);
        }

        return ($"Failed (exit {exitCode})", FormatGenericUpgradeFailureTip(exitCode, output, norwegian), null);
    }

    /// <summary>
    /// True when a machine-scope upgrade missed a package that is installed for the current user
    /// (typical Store/MSIX). Callers retry without <c>--scope machine</c>.
    /// </summary>
    public static bool IsMachineScopeMiss(int exitCode, string? output)
    {
        if (exitCode == 0) return false;
        if (exitCode == ExitUpdateNotApplicable || exitCode == ExitNoApplicationsFound)
            return true;
        // A later installer/download failure must not be treated as a scope miss just
        // because an earlier machine-scope attempt printed "No available upgrade found".
        if (exitCode == ExitInstallFailed || exitCode == ExitInstallTechnologyMismatch)
            return false;
        if (string.IsNullOrWhiteSpace(output)) return false;
        return output.Contains("No available upgrade found", StringComparison.OrdinalIgnoreCase)
            || output.Contains("No applicable update found", StringComparison.OrdinalIgnoreCase)
            || output.Contains("No installed package found", StringComparison.OrdinalIgnoreCase)
            || output.Contains("Installer scope does not match", StringComparison.OrdinalIgnoreCase);
    }

    internal static string FormatGenericUpgradeFailureTip(int exitCode, string? output, bool norwegian)
    {
        string hex = "0x" + unchecked((uint)exitCode).ToString("X8");
        string header = norwegian
            ? $"WinGet exit {exitCode} ({hex})."
            : $"WinGet exit {exitCode} ({hex}).";
        if (string.IsNullOrWhiteSpace(output))
            return header;
        return header + "\n\n" + output.Trim();
    }

    internal static List<string> BuildUpgradeArguments(string packageId, bool machineScope, bool passMsiAllUsers)
    {
        ValidatePackageId(packageId);
        var args = new List<string> { "upgrade", "--id", packageId, "--exact", "--accept-source-agreements", "--accept-package-agreements", "--disable-interactivity" };
        if (machineScope)
            args.AddRange(new[] { "--scope", "machine" });
        // Only after an MSI "already installed for everyone" refusal — some EXE installers reject unknown args.
        if (passMsiAllUsers)
            args.AddRange(new[] { "--custom", MsiAllUsersCustom });
        return args;
    }

    private static string CombineUpgradeOutput(string first, string second)
    {
        if (string.IsNullOrWhiteSpace(second)) return first;
        if (string.IsNullOrWhiteSpace(first)) return second;
        return first + Environment.NewLine + second;
    }

    /// <summary>
    /// True when WinGet's installer log says the product is already installed for everyone
    /// and MSI refused the upgrade (1603 / WinGet 0x8A150006) until ALLUSERS=1 is passed.
    /// </summary>
    public static bool IsAllUsersScopeMismatch(int exitCode, string? output)
    {
        if (exitCode == 0 || string.IsNullOrWhiteSpace(output)) return false;
        bool installerFailed = exitCode == ExitInstallFailed
            || output.Contains("Installer failed with exit code: 1603", StringComparison.OrdinalIgnoreCase);
        if (!installerFailed) return false;
        if (LogIndicatesAllUsersScopeMismatch(output)) return true;
        if (!TryGetInstallerLogPath(output, out string? path)) return false;
        return LogIndicatesAllUsersScopeMismatch(TryReadInstallerLog(path));
    }

    internal static bool LogIndicatesAllUsersScopeMismatch(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return text.Contains("already installed for everyone", StringComparison.OrdinalIgnoreCase)
            || text.Contains("pass ALLUSERS=1", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Choose Everyone to update", StringComparison.OrdinalIgnoreCase);
    }

    internal static string BuildElevatedUpgradeArguments(
        string wingetPath, string packageId, string outputPath, bool passMsiAllUsers = true)
    {
        ValidatePackageId(packageId);
        if (!IsSafeCmdToken(wingetPath) || !IsSafeCmdToken(outputPath))
            throw new InvalidOperationException("WinGet path cannot be passed to the elevated command.");
        string custom = passMsiAllUsers ? " --custom " + MsiAllUsersCustom : "";
        return "/c \"\"" + wingetPath + "\" upgrade --id " + packageId
            + " --exact --scope machine" + custom
            + " --accept-source-agreements --accept-package-agreements --disable-interactivity > \""
            + outputPath + "\" 2>&1\"";
    }

    private static async Task<(int ExitCode, string Output)> UpgradeElevatedAsync(
        string packageId, CancellationToken cancellationToken, bool passMsiAllUsers = true)
    {
        ValidatePackageId(packageId);
        string wingetPath = ResolveWingetExecutable();
        string outputPath = Path.Combine(Path.GetTempPath(), "UpdateExpress-winget-" + Guid.NewGuid().ToString("N") + ".log");
        if (!IsSafeCmdToken(outputPath))
            outputPath = Path.Combine(Path.GetTempPath(), "UpdateExpress-winget-upgrade.log");
        string arguments = BuildElevatedUpgradeArguments(wingetPath, packageId, outputPath, passMsiAllUsers);
        var psi = new ProcessStartInfo(Environment.SystemDirectory + "\\cmd.exe")
        {
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Environment.SystemDirectory
        };
        try
        {
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Windows did not start the elevated WinGet upgrade.");
            try { await proc.WaitForExitAsync(cancellationToken); }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                throw;
            }
            string captured = TryReadInstallerLog(outputPath) ?? "";
            return (proc.ExitCode, captured);
        }
        catch (Exception ex) when (ex.HResult == unchecked((int)0x800704C7))
        {
            return (1223, AdministratorApprovalCancelled);
        }
        finally
        {
            try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { }
        }
    }

    private static void ValidatePackageId(string packageId)
    {
        // Never pass a package ID through a shell. Execute only the exact ID returned by the scan.
        if (string.IsNullOrWhiteSpace(packageId) || packageId.Any(c => !(char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or '+')))
            throw new ArgumentException("Invalid package ID.");
    }

    private static string ResolveWingetExecutable()
    {
        string local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", "winget.exe");
        if (File.Exists(local) && IsSafeCmdToken(local)) return local;
        return "winget";
    }

    private static bool IsSafeCmdToken(string value) =>
        value.Length > 0 && value.IndexOfAny(['"', '&', '|', '%', '!', '\r', '\n', '^', '<', '>']) < 0;

    private static readonly Regex InstallerLogPathRegex = new(
        @"Installer log is available at:\s*(?<path>[^\r\n]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static bool TryGetInstallerLogPath(string output, out string path)
    {
        var match = InstallerLogPathRegex.Match(output);
        path = match.Success ? match.Groups["path"].Value.Trim().Trim('"') : "";
        return path.Length > 0;
    }

    private static string? TryReadInstallerLog(string path)
    {
        try
        {
            string full = Path.GetFullPath(path.Trim().Trim('"'));
            if (!full.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) return null;
            var info = new FileInfo(full);
            if (!info.Exists || info.Length <= 0 || info.Length > 2_000_000) return null;
            using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            int take = (int)Math.Min(stream.Length, 262_144);
            var buffer = new byte[take];
            int read = stream.Read(buffer, 0, take);
            return DecodeInstallerLog(buffer, read);
        }
        catch
        {
            return null;
        }
    }

    internal static string DecodeInstallerLog(byte[] buffer, int count)
    {
        if (count >= 2 && buffer[0] == 0xFF && buffer[1] == 0xFE)
            return Encoding.Unicode.GetString(buffer, 2, count - 2);
        if (count >= 2 && buffer[0] == 0xFE && buffer[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(buffer, 2, count - 2);
        if (count >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF)
            return Encoding.UTF8.GetString(buffer, 3, count - 3);
        int zeros = 0;
        int sample = Math.Min(count, 64);
        for (int i = 1; i < sample; i += 2)
            if (buffer[i] == 0) zeros++;
        if (sample > 8 && zeros > sample / 4)
            return Encoding.Unicode.GetString(buffer, 0, count);
        return Encoding.UTF8.GetString(buffer, 0, count);
    }
    private static List<AppUpdate> ParseTable(string output)
    {
        var result = new List<AppUpdate>();
        var lines = output.Replace("\r", "").Split('\n');
        var headerIndex = Array.FindIndex(lines, line => Regex.IsMatch(line, @"(?i)\b(Id|ID)\s+\b(Version|Versjon)\b") && Regex.IsMatch(line, @"(?i)\b(Available|Tilgjengelig)\b"));
        if (headerIndex < 0 || headerIndex + 1 >= lines.Length) return result;
        var header = lines[headerIndex];
        int id = header.IndexOf("Id", StringComparison.OrdinalIgnoreCase);
        int version = header.IndexOf("Version", StringComparison.OrdinalIgnoreCase);
        if (version < 0) version = header.IndexOf("Versjon", StringComparison.OrdinalIgnoreCase);
        int available = header.IndexOf("Available", StringComparison.OrdinalIgnoreCase);
        if (available < 0) available = header.IndexOf("Tilgjengelig", StringComparison.OrdinalIgnoreCase);
        int source = header.IndexOf("Source", StringComparison.OrdinalIgnoreCase);
        if (source < 0) source = header.IndexOf("Kilde", StringComparison.OrdinalIgnoreCase);
        if (id <= 0 || version <= id || available <= version) return result;
        foreach (var line in lines.Skip(headerIndex + 1))
        {
            if (string.IsNullOrWhiteSpace(line) || line.Trim().All(c => c == '-' || c == '─')) continue;
            if (line.Length < available + 1) continue;
            var name = line[..Math.Min(id, line.Length)].Trim();
            var package = line[id..Math.Min(version, line.Length)].Trim();
            var installed = line[version..Math.Min(available, line.Length)].Trim();
            var latest = (source > available && line.Length > source ? line[available..source] : line[available..]).Trim();
            if (name.Length == 0 || package.Length == 0 || installed.Length == 0 || latest.Length == 0) continue;
            result.Add(new(name, package, installed, latest));
        }
        return result;
    }
}
