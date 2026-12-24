using System;
using System.IO;
using System.Text;
using System.Text.Json;
using UpdateExpress.Services.UpdateHealth;

namespace UpdateExpress.Services;

/// <summary>
/// Installer defaults used by a generated unattended script. Scope, shortcuts, and the
/// Windows service are not on the Maintenance or Settings pages.
/// </summary>
internal static class UnattendedInstallDefaults
{
    internal const string Scope = "machine";
    internal const bool DesktopShortcut = true;
    internal const bool StartMenuShortcut = true;
    internal const bool TaskbarPin = true;
    internal const bool BackgroundAgent = true;
    internal const bool WindowsService = true;
}

internal sealed class UnattendedInstallSnapshot
{
    internal required UpdatePolicy Policy { get; init; }
    internal required ReminderSchedule Schedule { get; init; }
    internal required bool UhpMonitoringEnabled { get; init; }
    internal required int UhpIntervalMinutes { get; init; }
    internal required string Version { get; init; }
    internal required string DownloadUrl { get; init; }

    internal static UnattendedInstallSnapshot LoadFromDisk()
    {
        var policy = UpdatePolicy.Load();
        policy.Normalize();
        policy.AutomaticFirmware = false;
        var schedule = ReminderSchedule.Load();
        ReadUhp(out bool monitoring, out int minutes);
        string version = ProductVersion.Display;
        return new UnattendedInstallSnapshot
        {
            Policy = policy,
            Schedule = schedule,
            UhpMonitoringEnabled = monitoring,
            UhpIntervalMinutes = minutes,
            Version = version,
            DownloadUrl = "https://github.com/MicroSystems-One/UpdateExpress/releases/download/v" + version +
                          "/UpdateExpress_v" + version + ".exe"
        };
    }

    private static void ReadUhp(out bool monitoring, out int minutes)
    {
        monitoring = true;
        minutes = 60;
        try
        {
            string path = Path.Combine(UpdateHealthMonitor.DirectoryPath, "uhp-cache.json");
            if (!File.Exists(path)) return;
            var stored = JsonSerializer.Deserialize<UpdateHealthMonitor.StoredHealth>(File.ReadAllText(path));
            if (stored is null) return;
            monitoring = stored.MonitoringEnabled;
            minutes = Math.Clamp(stored.RefreshMinutes, 15, 1440);
        }
        catch
        {
            // Keep the monitor defaults when the cache cannot be read.
        }
    }
}

internal static class UnattendedInstallScript
{
    internal static string Build(UnattendedInstallSnapshot snapshot)
    {
        snapshot.Policy.Normalize();
        snapshot.Policy.AutomaticFirmware = false;
        string policyJson = JsonSerializer.Serialize(snapshot.Policy, new JsonSerializerOptions { WriteIndented = true });
        string scheduleJson = JsonSerializer.Serialize(snapshot.Schedule, new JsonSerializerOptions { WriteIndented = true });
        var sb = new StringBuilder();
        sb.AppendLine("# Update Express unattended install");
        sb.AppendLine("# Generated from the saved Maintenance and Settings values.");
        sb.AppendLine("# Unsaved Maintenance edits are not included.");
        sb.AppendLine("# Installation scope, shortcuts, and the Windows service use the installer defaults:");
        sb.AppendLine("# all users, desktop shortcut, Start menu, taskbar pin, background agent, and Windows service.");
        sb.AppendLine("# This script installs Update Express and writes this app's own policy and settings.");
        sb.AppendLine("# It does not change Windows Update policy, the system proxy, or Windows security settings.");
        sb.AppendLine("# It does not stop N-able PME.");
        sb.AppendLine("# Automatic restart stays as the saved Maintenance choice.");
        sb.AppendLine("# Install Windows updates when no user is logged on stays as the saved Maintenance value.");
        sb.AppendLine("# Silent install keeps that choice off unless the saved Maintenance value is on.");
        sb.AppendLine("[CmdletBinding()]");
        sb.AppendLine("param(");
        sb.AppendLine("    [string]$ExePath");
        sb.AppendLine(")");
        sb.AppendLine();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine("$ProgressPreference = 'SilentlyContinue'");
        sb.AppendLine("$Version = " + PsQuote(snapshot.Version));
        sb.AppendLine("$DownloadUrl = " + PsQuote(snapshot.DownloadUrl));
        sb.AppendLine("$PolicyJson = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(" + PsQuote(ToBase64(policyJson)) + "))");
        sb.AppendLine("$ScheduleJson = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(" + PsQuote(ToBase64(scheduleJson)) + "))");
        sb.AppendLine("$UhpMonitoringEnabled = $" + (snapshot.UhpMonitoringEnabled ? "true" : "false"));
        sb.AppendLine("$UhpIntervalMinutes = " + snapshot.UhpIntervalMinutes);
        sb.AppendLine("$Scope = " + PsQuote(UnattendedInstallDefaults.Scope));
        sb.AppendLine("$Desktop = " + Flag(UnattendedInstallDefaults.DesktopShortcut));
        sb.AppendLine("$StartMenu = " + Flag(UnattendedInstallDefaults.StartMenuShortcut));
        sb.AppendLine("$Agent = " + Flag(UnattendedInstallDefaults.BackgroundAgent));
        sb.AppendLine("$Taskbar = " + Flag(UnattendedInstallDefaults.TaskbarPin));
        sb.AppendLine("$WindowsService = $" + (UnattendedInstallDefaults.WindowsService ? "true" : "false"));
        sb.AppendLine();
        sb.AppendLine("function Test-UeAdmin {");
        sb.AppendLine("    $id = [Security.Principal.WindowsIdentity]::GetCurrent()");
        sb.AppendLine("    $principal = New-Object Security.Principal.WindowsPrincipal($id)");
        sb.AppendLine("    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("function ConvertTo-UeQuotedArgument([string]$Value) {");
        sb.AppendLine("    if ([string]::IsNullOrEmpty($Value)) { return '\"\"' }");
        sb.AppendLine("    return '\"' + $Value.Replace('\"', '\\\"') + '\"'");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("if (-not (Test-UeAdmin)) {");
        sb.AppendLine("    $relaunch = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (ConvertTo-UeQuotedArgument $PSCommandPath))");
        sb.AppendLine("    if ($ExePath) { $relaunch += @('-ExePath', (ConvertTo-UeQuotedArgument $ExePath)) }");
        sb.AppendLine("    $p = Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $relaunch -Wait -PassThru");
        sb.AppendLine("    if ($null -eq $p) { throw 'Administrator rights are required.' }");
        sb.AppendLine("    exit $p.ExitCode");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("function Get-UeInteractiveLocalAppData {");
        sb.AppendLine("    $roots = New-Object System.Collections.Generic.List[string]");
        sb.AppendLine("    try {");
        sb.AppendLine("        $loggedOn = (Get-CimInstance -ClassName Win32_ComputerSystem -ErrorAction SilentlyContinue).UserName");
        sb.AppendLine("        if ($loggedOn -and $loggedOn -notmatch '^(SYSTEM|LOCAL SERVICE|NETWORK SERVICE)$') {");
        sb.AppendLine("            $sid = (New-Object System.Security.Principal.NTAccount($loggedOn)).Translate([System.Security.Principal.SecurityIdentifier]).Value");
        sb.AppendLine("            $profilePath = (Get-ItemProperty \"HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\ProfileList\\$sid\" -ErrorAction SilentlyContinue).ProfileImagePath");
        sb.AppendLine("            if ($profilePath) {");
        sb.AppendLine("                $local = Join-Path $profilePath 'AppData\\Local'");
        sb.AppendLine("                if (Test-Path -LiteralPath $local) { $roots.Add($local) }");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("    } catch { }");
        sb.AppendLine("    if ($env:LOCALAPPDATA -and $env:LOCALAPPDATA -notmatch 'systemprofile') { $roots.Add($env:LOCALAPPDATA) }");
        sb.AppendLine("    return $roots | Select-Object -Unique");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("function Write-UeJson([string]$Path, [string]$Json) {");
        sb.AppendLine("    $dir = Split-Path -Parent $Path");
        sb.AppendLine("    New-Item -ItemType Directory -Force -Path $dir | Out-Null");
        sb.AppendLine("    [IO.File]::WriteAllText($Path, $Json, (New-Object System.Text.UTF8Encoding($false)))");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("function Write-UeAppFiles {");
        sb.AppendLine("    foreach ($local in Get-UeInteractiveLocalAppData) {");
        sb.AppendLine("        Write-UeJson (Join-Path $local 'UpdateExpress\\update-policy.json') $PolicyJson");
        sb.AppendLine("        Write-UeJson (Join-Path $local 'UpdateExpress\\schedule.json') $ScheduleJson");
        sb.AppendLine("        $uhpDir = Join-Path $local 'MicroSystems\\Update Express'");
        sb.AppendLine("        $uhpPath = Join-Path $uhpDir 'uhp-cache.json'");
        sb.AppendLine("        $uhp = [ordered]@{ MonitoringEnabled = [bool]$UhpMonitoringEnabled; RefreshMinutes = [int]$UhpIntervalMinutes }");
        sb.AppendLine("        if (Test-Path -LiteralPath $uhpPath) {");
        sb.AppendLine("            try {");
        sb.AppendLine("                $existing = Get-Content -LiteralPath $uhpPath -Raw | ConvertFrom-Json");
        sb.AppendLine("                $existing | Add-Member -NotePropertyName MonitoringEnabled -NotePropertyValue ([bool]$UhpMonitoringEnabled) -Force");
        sb.AppendLine("                $existing | Add-Member -NotePropertyName RefreshMinutes -NotePropertyValue ([int]$UhpIntervalMinutes) -Force");
        sb.AppendLine("                Write-UeJson $uhpPath ($existing | ConvertTo-Json -Depth 8)");
        sb.AppendLine("                continue");
        sb.AppendLine("            } catch { }");
        sb.AppendLine("        }");
        sb.AppendLine("        Write-UeJson $uhpPath ($uhp | ConvertTo-Json -Depth 4)");
        sb.AppendLine("    }");
        sb.AppendLine("    $machineDir = Join-Path $env:ProgramData 'MicroSystems\\Update Express'");
        sb.AppendLine("    Write-UeJson (Join-Path $machineDir 'update-policy.json') $PolicyJson");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("if (-not $ExePath) {");
        sb.AppendLine("    $machineExe = Join-Path ${env:ProgramFiles} 'MicroSystems\\Update Express\\UpdateExpress.exe'");
        sb.AppendLine("    $userExe = Join-Path $env:LOCALAPPDATA 'MicroSystems\\Update Express\\UpdateExpress.exe'");
        sb.AppendLine("    if (Test-Path -LiteralPath $machineExe) { $ExePath = $machineExe }");
        sb.AppendLine("    elseif (Test-Path -LiteralPath $userExe) { $ExePath = $userExe }");
        sb.AppendLine("    else {");
        sb.AppendLine("        $ExePath = Join-Path $env:TEMP (\"UpdateExpress_v$Version.exe\")");
        sb.AppendLine("        Invoke-WebRequest -Uri $DownloadUrl -OutFile $ExePath -UseBasicParsing");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine("if (-not (Test-Path -LiteralPath $ExePath)) { throw \"EXE not found: $ExePath\" }");
        sb.AppendLine("$ExePath = (Resolve-Path -LiteralPath $ExePath).Path");
        sb.AppendLine();
        sb.AppendLine("Write-UeAppFiles");
        sb.AppendLine("$env:UE_SILENT = '1'");
        sb.AppendLine("$installArgs = @('--apply-maintenance', 'install', '0', (ConvertTo-UeQuotedArgument $ExePath), $Scope, $Desktop, $StartMenu, $Agent, $Taskbar)");
        sb.AppendLine("if ($WindowsService) { $installArgs += '--windows-service' }");
        sb.AppendLine("$installArgs += '--silent'");
        sb.AppendLine("$install = Start-Process -FilePath $ExePath -ArgumentList $installArgs -Wait -PassThru -WindowStyle Hidden");
        sb.AppendLine("if ($null -eq $install -or $install.ExitCode -notin 0, $null) { throw \"Silent install failed (exit $($install.ExitCode)).\" }");
        sb.AppendLine();
        sb.AppendLine("Write-UeAppFiles");
        sb.AppendLine("$installed = Join-Path ${env:ProgramFiles} 'MicroSystems\\Update Express\\UpdateExpress.exe'");
        sb.AppendLine("if (-not (Test-Path -LiteralPath $installed)) { $installed = $ExePath }");
        sb.AppendLine("$finalizeArgs = @('--finalize-shortcuts', $Scope, $Desktop, $StartMenu, $Agent, $Taskbar, '--silent')");
        sb.AppendLine("$finalize = Start-Process -FilePath $installed -ArgumentList $finalizeArgs -Wait -PassThru -WindowStyle Hidden");
        sb.AppendLine("if ($null -eq $finalize -or $finalize.ExitCode -notin 0, $null) { throw \"Finalize shortcuts failed (exit $($finalize.ExitCode)).\" }");
        sb.AppendLine("Write-Output 'Update Express unattended install finished.'");
        return sb.ToString();
    }

    internal static string WindowNotes(bool norwegian, bool windowsServer, bool savedAutoRebootEnabled)
    {
        var notes = new StringBuilder();
        if (norwegian)
        {
            notes.AppendLine("Skriptet bruker de lagrede verdiene fra Vedlikehold og Innstillinger. Ulagrede endringer på Vedlikehold er ikke med.");
            notes.AppendLine("Installasjonsomfang, snarveier og Windows-tjenesten står ikke på de sidene. Skriptet bruker installasjonsprogrammets gjeldende standarder: alle brukere, snarvei på skrivebord, Start-meny og oppgavelinje, bakgrunnsagent og Windows-tjeneste.");
            notes.AppendLine("Skriptet kan installere appen og skrive appens egen policy og innstillinger. Det endrer ikke Windows Update-policy, systemproxy eller Windows-sikkerhetsinnstillinger. Det stopper ikke N-able PME.");
            if (windowsServer)
            {
                notes.AppendLine(savedAutoRebootEnabled
                    ? "Windows Server: det lagrede valget slår allerede på automatisk omstart. Skriptet beholder det valget."
                    : "Windows Server: automatisk omstart slås ikke på. Det lagrede valget har den av.");
            }
        }
        else
        {
            notes.AppendLine("The script uses the saved Maintenance and Settings values. Unsaved Maintenance edits are not included.");
            notes.AppendLine("Installation scope, shortcuts, and the Windows service are not on those pages. The script uses the installer's current defaults: all users, desktop shortcut, Start menu, taskbar pin, background agent, and Windows service.");
            notes.AppendLine("The script may install the app and write the app's own policy and settings. It does not change Windows Update policy, the system proxy, or Windows security settings. It does not stop N-able PME.");
            if (windowsServer)
            {
                notes.AppendLine(savedAutoRebootEnabled
                    ? "Windows Server: the saved choice already turns automatic restart on. The script keeps that choice."
                    : "Windows Server: automatic restart is not turned on. The saved choice leaves it off.");
            }
        }
        return notes.ToString().TrimEnd();
    }

    private static string Flag(bool on) => on ? "'1'" : "'0'";

    private static string ToBase64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private static string PsQuote(string value) => "'" + (value ?? "").Replace("'", "''") + "'";
}
