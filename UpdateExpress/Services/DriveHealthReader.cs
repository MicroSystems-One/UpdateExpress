using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace UpdateExpress.Services;

internal enum DriveHealthLevel
{
    Unknown,
    Good,
    Caution,
    Bad
}

internal sealed class DriveSmartRow
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Raw { get; init; } = "";
    public DriveHealthLevel Level { get; init; } = DriveHealthLevel.Unknown;
}

internal sealed class DriveHealthInfo
{
    public int DiskNumber { get; init; }
    public string Model { get; init; } = "";
    public string FriendlyName { get; init; } = "";
    public string SerialNumber { get; init; } = "";
    public string Firmware { get; init; } = "";
    public string InterfaceType { get; init; } = "";
    public string BusType { get; init; } = "";
    public string MediaType { get; init; } = "";
    public string DriveLetters { get; init; } = "";
    public long SizeBytes { get; init; }
    public string HealthStatus { get; init; } = "";
    public string OperationalStatus { get; init; } = "";
    public double? TemperatureC { get; init; }
    public int? HealthPercent { get; init; }
    public DriveHealthLevel Level { get; init; }
    public bool? PredictFailure { get; init; }
    public int? PowerOnHours { get; init; }
    public int? WearPercent { get; init; }
    public long? ReadErrors { get; init; }
    public long? WriteErrors { get; init; }
    public bool ReliabilityCountersAvailable { get; init; }
    public bool SmartStatusAvailable { get; init; }
    public string Notes { get; init; } = "";

    public string DisplayName =>
        string.IsNullOrWhiteSpace(Model) ? (FriendlyName.Length > 0 ? FriendlyName : $"Disk {DiskNumber}") : Model;

    public string CapacityText => DriveHealthReader.FormatBytes(SizeBytes);
}

/// <summary>
/// Reads local drive identity and health via Storage CIM (MSFT_PhysicalDisk), Win32_DiskDrive,
/// optional FailurePredictStatus, and StorageReliabilityCounter when the session can access it.
/// Full NVMe SMART attribute tables (as in CrystalDiskInfo) need a privileged IOCTL path Windows
/// does not expose to standard apps — we surface the Windows health summary instead.
/// </summary>
internal static class DriveHealthReader
{
    internal static async Task<IReadOnlyList<DriveHealthInfo>> ReadAsync(CancellationToken cancellationToken)
    {
        string? json = await Task.Run(RunQuery, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<DriveHealthInfo>();
        return Parse(json);
    }

    internal static DriveHealthLevel LevelFromHealthStatus(string? status, bool? predictFailure)
    {
        if (predictFailure == true) return DriveHealthLevel.Bad;
        string s = (status ?? "").Trim();
        if (s.Equals("Healthy", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("OK", StringComparison.OrdinalIgnoreCase))
            return DriveHealthLevel.Good;
        if (s.Equals("Warning", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("Degraded", StringComparison.OrdinalIgnoreCase))
            return DriveHealthLevel.Caution;
        if (s.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("Failing", StringComparison.OrdinalIgnoreCase))
            return DriveHealthLevel.Bad;
        return DriveHealthLevel.Unknown;
    }

    internal static int? PercentFromLevel(DriveHealthLevel level, int? wearPercent) => level switch
    {
        DriveHealthLevel.Good => wearPercent is int w ? Math.Clamp(100 - w, 1, 100) : 100,
        DriveHealthLevel.Caution => 50,
        DriveHealthLevel.Bad => 10,
        _ => null
    };

    internal static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "—";
        double gb = bytes / (1000.0 * 1000.0 * 1000.0); // decimal GB like CrystalDiskInfo
        if (gb >= 1000)
            return (gb / 1000.0).ToString("0.0", CultureInfo.CurrentCulture) + " TB";
        return gb.ToString("0.0", CultureInfo.CurrentCulture) + " GB";
    }

    internal static string HealthLabel(DriveHealthLevel level, bool norwegian) => level switch
    {
        DriveHealthLevel.Good => AppLanguage.ForLanguage("Good", norwegian ? "no" : "en"),
        DriveHealthLevel.Caution => AppLanguage.ForLanguage("Caution", norwegian ? "no" : "en"),
        DriveHealthLevel.Bad => AppLanguage.ForLanguage("Bad", norwegian ? "no" : "en"),
        _ => AppLanguage.ForLanguage("Unknown", norwegian ? "no" : "en")
    };

    internal static string HealthColorHex(DriveHealthLevel level) => level switch
    {
        DriveHealthLevel.Good => "#005FB8",
        DriveHealthLevel.Caution => "#C9A227",
        DriveHealthLevel.Bad => "#C62828",
        _ => "#5D5D5D"
    };

    /// <summary>
    /// Windows PowerShell 5.1's ConvertTo-Json emits a bare object for one disk and an array for
    /// two or more. Accept both shapes so a single NVMe (common on ThinkCentre) is not dropped.
    /// </summary>
    internal static IReadOnlyList<DriveHealthInfo> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        IEnumerable<JsonElement> elements = root.ValueKind switch
        {
            JsonValueKind.Array => root.EnumerateArray(),
            JsonValueKind.Object => new[] { root },
            _ => Array.Empty<JsonElement>()
        };
        var list = new List<DriveHealthInfo>();
        foreach (var el in elements)
        {
            bool? predict = el.TryGetProperty("PredictFailure", out var pf) && pf.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? pf.GetBoolean()
                : null;
            string health = Text(el, "HealthStatus");
            var level = LevelFromHealthStatus(health, predict);
            int? wear = Int(el, "Wear");
            bool reliability = el.TryGetProperty("Reliability", out var rel) && rel.ValueKind == JsonValueKind.True;
            bool smart = el.TryGetProperty("SmartAvailable", out var sm) && sm.ValueKind == JsonValueKind.True;
            var notes = new List<string>();
            if (!reliability) notes.Add("Storage reliability counters unavailable (often needs administrator).");
            if (!smart) notes.Add("Low-level SMART attribute table not exposed by Windows to this app.");

            list.Add(new DriveHealthInfo
            {
                DiskNumber = Int(el, "DiskNumber") ?? 0,
                Model = Text(el, "Model"),
                FriendlyName = Text(el, "FriendlyName"),
                SerialNumber = CleanSerial(Text(el, "SerialNumber")),
                Firmware = Text(el, "Firmware"),
                InterfaceType = Text(el, "Interface"),
                BusType = Text(el, "BusType"),
                MediaType = Text(el, "MediaType"),
                DriveLetters = Text(el, "Letters"),
                SizeBytes = Long(el, "Size") ?? 0,
                HealthStatus = health,
                OperationalStatus = Text(el, "OperationalStatus"),
                TemperatureC = Double(el, "Temperature"),
                HealthPercent = PercentFromLevel(level, wear),
                Level = level,
                PredictFailure = predict,
                PowerOnHours = Int(el, "PowerOnHours"),
                WearPercent = wear,
                ReadErrors = Long(el, "ReadErrors"),
                WriteErrors = Long(el, "WriteErrors"),
                ReliabilityCountersAvailable = reliability,
                SmartStatusAvailable = smart,
                Notes = string.Join(" ", notes)
            });
        }
        return list.OrderBy(d => d.DiskNumber).ToList();
    }

    internal static IReadOnlyList<DriveSmartRow> BuildSummaryRows(DriveHealthInfo drive, bool norwegian)
    {
        var rows = new List<DriveSmartRow>
        {
            new()
            {
                Id = "HS",
                Name = AppLanguage.ForLanguage("Health status (Windows)", norwegian ? "no" : "en"),
                Raw = string.IsNullOrWhiteSpace(drive.HealthStatus) ? "—" : AppLanguage.ForLanguage(drive.HealthStatus, norwegian ? "no" : "en"),
                Level = drive.Level
            },
            new()
            {
                Id = "OP",
                Name = AppLanguage.ForLanguage("Operational status", norwegian ? "no" : "en"),
                Raw = string.IsNullOrWhiteSpace(drive.OperationalStatus) ? "—" : drive.OperationalStatus,
                Level = drive.Level
            }
        };
        if (drive.PredictFailure is bool pred)
        {
            rows.Add(new DriveSmartRow
            {
                Id = "PF",
                Name = AppLanguage.ForLanguage("SMART failure prediction", norwegian ? "no" : "en"),
                Raw = pred
                    ? (AppLanguage.ForLanguage("Failure predicted", norwegian ? "no" : "en"))
                    : (AppLanguage.ForLanguage("No failure predicted", norwegian ? "no" : "en")),
                Level = pred ? DriveHealthLevel.Bad : DriveHealthLevel.Good
            });
        }
        if (drive.TemperatureC is double temp)
        {
            rows.Add(new DriveSmartRow
            {
                Id = "TC",
                Name = AppLanguage.ForLanguage("Temperature", norwegian ? "no" : "en"),
                Raw = temp.ToString("0", CultureInfo.InvariantCulture) + " °C",
                Level = temp >= 70 ? DriveHealthLevel.Bad : temp >= 55 ? DriveHealthLevel.Caution : DriveHealthLevel.Good
            });
        }
        if (drive.WearPercent is int w)
        {
            rows.Add(new DriveSmartRow
            {
                Id = "WR",
                Name = AppLanguage.ForLanguage("Wear (used %)", norwegian ? "no" : "en"),
                Raw = w.ToString(CultureInfo.InvariantCulture) + " %",
                Level = w >= 90 ? DriveHealthLevel.Bad : w >= 70 ? DriveHealthLevel.Caution : DriveHealthLevel.Good
            });
        }
        if (drive.PowerOnHours is int hours)
        {
            rows.Add(new DriveSmartRow
            {
                Id = "PH",
                Name = AppLanguage.ForLanguage("Power-on hours", norwegian ? "no" : "en"),
                Raw = hours.ToString("N0", CultureInfo.CurrentCulture),
                Level = DriveHealthLevel.Unknown
            });
        }
        if (drive.ReadErrors is long re)
        {
            rows.Add(new DriveSmartRow
            {
                Id = "RE",
                Name = AppLanguage.ForLanguage("Read errors total", norwegian ? "no" : "en"),
                Raw = re.ToString("N0", CultureInfo.CurrentCulture),
                Level = re > 0 ? DriveHealthLevel.Caution : DriveHealthLevel.Good
            });
        }
        if (drive.WriteErrors is long we)
        {
            rows.Add(new DriveSmartRow
            {
                Id = "WE",
                Name = AppLanguage.ForLanguage("Write errors total", norwegian ? "no" : "en"),
                Raw = we.ToString("N0", CultureInfo.CurrentCulture),
                Level = we > 0 ? DriveHealthLevel.Caution : DriveHealthLevel.Good
            });
        }
        if (!drive.ReliabilityCountersAvailable)
        {
            rows.Add(new DriveSmartRow
            {
                Id = "RC",
                Name = AppLanguage.ForLanguage("Reliability counters", norwegian ? "no" : "en"),
                Raw = AppLanguage.ForLanguage("Unavailable without administrator", norwegian ? "no" : "en"),
                Level = DriveHealthLevel.Unknown
            });
        }
        return rows;
    }

    private static string? RunQuery()
    {
        const string script = """
            $ErrorActionPreference='SilentlyContinue'
            $predict = @{}
            try {
              Get-CimInstance -Namespace root/wmi -ClassName MSStorageDriver_FailurePredictStatus | ForEach-Object {
                $key = ([string]$_.InstanceName).ToUpperInvariant()
                $predict[$key] = [bool]$_.PredictFailure
              }
            } catch {}
            $disks = @()
            $physical = @(Get-CimInstance -Namespace root/Microsoft/Windows/Storage -ClassName MSFT_PhysicalDisk)
            if ($physical.Count -eq 0) { $physical = @(Get-PhysicalDisk) }
            $wmi = @(Get-CimInstance -ClassName Win32_DiskDrive)
            foreach ($p in $physical) {
              $num = [int]$p.DeviceId
              $model = [string]$p.Model
              if ([string]::IsNullOrWhiteSpace($model)) { $model = [string]$p.FriendlyName }
              $serial = [string]$p.SerialNumber
              $w = $wmi | Where-Object {
                $sn = ([string]$_.SerialNumber).Trim()
                ($sn.Length -gt 0 -and $serial.Trim().Length -gt 0 -and $sn -eq $serial.Trim()) -or
                ([string]$_.Model -like ('*' + ($model.Split(' ')[0]) + '*') -and [int]$_.Index -eq $num)
              } | Select-Object -First 1
              if (-not $w) { $w = $wmi | Where-Object { [int]$_.Index -eq $num } | Select-Object -First 1 }
              $letters = @(Get-Partition -DiskNumber $num -ErrorAction SilentlyContinue |
                Where-Object { $_.DriveLetter -and [int][char]$_.DriveLetter -ge 65 } |
                ForEach-Object { ([string]$_.DriveLetter) + ':' }) -join ', '
              $temp = $null
              $wear = $null; $poh = $null; $re = $null; $we = $null; $reliability = $false
              try {
                $c = $p | Get-StorageReliabilityCounter -ErrorAction Stop
                if ($c) {
                  $reliability = $true
                  if ($null -ne $c.Temperature -and [int]$c.Temperature -gt 0) { $temp = [double]$c.Temperature }
                  if ($null -ne $c.Wear) { $wear = [int]$c.Wear }
                  if ($null -ne $c.PowerOnHours) { $poh = [int]$c.PowerOnHours }
                  if ($null -ne $c.ReadErrorsTotal) { $re = [int64]$c.ReadErrorsTotal }
                  if ($null -ne $c.WriteErrorsTotal) { $we = [int64]$c.WriteErrorsTotal }
                }
              } catch {}
              if ($null -eq $temp -and $null -ne $p.Temperature -and [int]$p.Temperature -gt 0) {
                $temp = [double]$p.Temperature
              }
              $pf = $null; $smart = $false
              foreach ($k in $predict.Keys) {
                if ($k -like ('*' + $serial.Trim().ToUpperInvariant() + '*') -or $k -like ('*PHYSICALDRIVE' + $num + '*')) {
                  $pf = [bool]$predict[$k]; $smart = $true; break
                }
              }
              if (-not $smart -and $predict.Count -eq 1) { $pf = @($predict.Values)[0]; $smart = $true }
              $disks += [pscustomobject]@{
                DiskNumber = $num
                FriendlyName = [string]$p.FriendlyName
                Model = $model
                SerialNumber = $serial
                Firmware = if ($w) { [string]$w.FirmwareRevision } else { '' }
                Interface = if ($w) { [string]$w.InterfaceType } else { [string]$p.BusType }
                BusType = [string]$p.BusType
                MediaType = if ($w -and [string]$w.MediaType) { [string]$w.MediaType } else { [string]$p.MediaType }
                Letters = $letters
                Size = [int64]$p.Size
                HealthStatus = [string]$p.HealthStatus
                OperationalStatus = ([string]$p.OperationalStatus)
                Temperature = $temp
                Wear = $wear
                PowerOnHours = $poh
                ReadErrors = $re
                WriteErrors = $we
                Reliability = $reliability
                PredictFailure = $pf
                SmartAvailable = $smart
              }
            }
            if ($disks.Count -eq 0) {
              foreach ($w in $wmi) {
                $disks += [pscustomobject]@{
                  DiskNumber = [int]$w.Index
                  FriendlyName = [string]$w.Caption
                  Model = [string]$w.Model
                  SerialNumber = [string]$w.SerialNumber
                  Firmware = [string]$w.FirmwareRevision
                  Interface = [string]$w.InterfaceType
                  BusType = [string]$w.InterfaceType
                  MediaType = [string]$w.MediaType
                  Letters = ''
                  Size = [int64]$w.Size
                  HealthStatus = [string]$w.Status
                  OperationalStatus = [string]$w.Status
                  Temperature = $null
                  Wear = $null
                  PowerOnHours = $null
                  ReadErrors = $null
                  WriteErrors = $null
                  Reliability = $false
                  PredictFailure = $null
                  SmartAvailable = $false
                }
              }
            }
            # PS 5.1 pipes a single object as {} (not [{}]); -InputObject @(...) always emits an array.
            ConvertTo-Json -InputObject @($disks) -Compress -Depth 4
            """;
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -EncodedCommand " + encoded,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = false,
                StandardOutputEncoding = Encoding.UTF8
            }
        };
        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(20000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            return null;
        }
        string output = outputTask.GetAwaiter().GetResult().Trim();
        return process.ExitCode == 0 && output.Length > 0 ? output : null;
    }

    private static string CleanSerial(string serial)
    {
        if (string.IsNullOrWhiteSpace(serial)) return "";
        var cleaned = new string(serial.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned;
    }

    private static string Text(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" :
        el.TryGetProperty(name, out v) && v.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False
            ? v.ToString()
            : "";

    private static int? Int(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i)) return i;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out i)) return i;
        return null;
    }

    private static long? Long(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long i)) return i;
        if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), out i)) return i;
        return null;
    }

    private static double? Double(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d)) return d;
        if (v.ValueKind == JsonValueKind.String &&
            double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
            return d;
        return null;
    }
}
