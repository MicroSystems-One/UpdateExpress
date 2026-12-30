using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace UpdateExpress.Services;

/// <summary>
/// Processor, memory, local storage and temperatures for the "This PC" window.
/// Everything comes from Windows itself: no driver is installed and no elevation is asked for.
/// A value Windows does not report stays null and is shown as unavailable, never estimated.
/// Reading can take a while (performance counters), so call <see cref="Read"/> off the UI thread.
/// </summary>
internal static class PcHardwareReader
{
    internal sealed record DriveUse(string Name, long TotalBytes, long UsedBytes);

    internal sealed record ThermalZone(string Name, double Celsius);

    internal sealed record GpuAdapter(string Name, double? Celsius, int? FanRpm = null);

    /// <summary>A fan speed Windows actually reported. Zero is kept only when a fan instance reported it.</summary>
    internal sealed record FanReading(string Name, int Rpm);

    /// <summary>Installed firmware Windows reports. Kind is bios, disk, or tpm.</summary>
    internal sealed record FirmwareItem(string Kind, string Name, string Version, string Detail);

    internal sealed record Snapshot
    {
        public string ProcessorName { get; init; } = "";
        public int? ProcessorMhz { get; init; }
        /// <summary>Memory fitted in the PC according to its firmware tables.</summary>
        public long? MemoryInstalledBytes { get; init; }
        /// <summary>Memory Windows can use; a little less than installed.</summary>
        public long? MemoryVisibleBytes { get; init; }
        public long? MemoryUsedBytes { get; init; }
        public IReadOnlyList<DriveUse> Drives { get; init; } = Array.Empty<DriveUse>();
        public IReadOnlyList<ThermalZone> ThermalZones { get; init; } = Array.Empty<ThermalZone>();
        public IReadOnlyList<GpuAdapter> GpuAdapters { get; init; } = Array.Empty<GpuAdapter>();
        public IReadOnlyList<FirmwareItem> Firmware { get; init; } = Array.Empty<FirmwareItem>();
        /// <summary>Processor time from two Windows samples. Null when Windows did not report it.</summary>
        public double? CpuUsagePercent { get; init; }
        /// <summary>Second processor-time sample, used only to see whether high usage was sustained.</summary>
        public double? CpuUsagePercentSecond { get; init; }
        public IReadOnlyList<FanReading> Fans { get; init; } = Array.Empty<FanReading>();
    }

    /// <summary>One row of the window: the text, its tooltip, and whether it is a real reading.</summary>
    internal sealed record Row(string Value, string Tooltip, bool Available);

    /// <summary>A labeled row under GPU temperature: BIOS, a disk, TPM, or one unavailable line.</summary>
    internal sealed record FirmwareLine(string Label, Row Row);

    internal sealed record Display(
        Row Processor, Row Memory, Row Storage, Row CpuTemperature, Row GpuTemperature,
        IReadOnlyList<FirmwareLine> Firmware,
        Row? FanRpm = null, Row? CpuUsage = null, Row? MemoryUsage = null, Row? DiskUsage = null, Row? DiskSpace = null);

    internal static Snapshot Read()
    {
        var memory = Try(ReadMemoryStatus);
        var cpuUsage = Try(ReadCpuUsage);
        return new Snapshot
        {
            ProcessorName = Try(ReadProcessorName) ?? "",
            ProcessorMhz = Try(ReadProcessorMhz),
            MemoryInstalledBytes = Try(ReadInstalledMemory),
            MemoryVisibleBytes = memory?.Total,
            MemoryUsedBytes = memory?.Used,
            Drives = Try(ReadDrives) ?? Array.Empty<DriveUse>(),
            ThermalZones = Try(ReadThermalZones) ?? Array.Empty<ThermalZone>(),
            GpuAdapters = Try(ReadGpuAdapters) ?? Array.Empty<GpuAdapter>(),
            Firmware = Try(ReadFirmware) ?? Array.Empty<FirmwareItem>(),
            CpuUsagePercent = cpuUsage?.First,
            CpuUsagePercentSecond = cpuUsage?.Second,
            Fans = Try(ReadFans) ?? Array.Empty<FanReading>()
        };
    }

    /// <summary>
    /// CPU, memory, and local drives only. Used by the Your computer dashboard
    /// so a refresh does not wait on temperatures, fans, or firmware.
    /// </summary>
    internal static Snapshot ReadLive()
    {
        var memory = Try(ReadMemoryStatus);
        var cpuUsage = Try(ReadCpuUsage);
        return new Snapshot
        {
            MemoryInstalledBytes = Try(ReadInstalledMemory),
            MemoryVisibleBytes = memory?.Total,
            MemoryUsedBytes = memory?.Used,
            Drives = Try(ReadDrives) ?? Array.Empty<DriveUse>(),
            CpuUsagePercent = cpuUsage?.First,
            CpuUsagePercentSecond = cpuUsage?.Second
        };
    }

    internal static string Unavailable(bool norwegian) => norwegian ? "Ikke tilgjengelig" : "Not available";

    internal static Display Describe(Snapshot s, bool norwegian)
    {
        var culture = norwegian ? CultureInfo.GetCultureInfo("nb-NO") : CultureInfo.InvariantCulture;
        string none = Unavailable(norwegian);

        string processor = FormatProcessor(s.ProcessorName, s.ProcessorMhz, culture);
        var processorRow = processor.Length == 0
            ? new Row(none, norwegian ? "Windows oppgir ikke prosessornavnet." : "Windows does not report the processor name.", false)
            : new Row(processor, processor, true);

        return new Display(processorRow, DescribeMemory(s, norwegian, culture), DescribeStorage(s, norwegian, culture),
            DescribeCpuTemperature(s, norwegian, culture), DescribeGpuTemperature(s, norwegian, culture),
            DescribeFirmware(s, norwegian),
            DescribeFan(s, norwegian),
            DescribeCpuUsage(s, norwegian, culture),
            DescribeMemoryUsage(s, norwegian, culture),
            DescribeDiskUsage(s, norwegian, culture),
            DescribeDiskSpace(s, norwegian, culture));
    }

    private static IReadOnlyList<FirmwareLine> DescribeFirmware(Snapshot s, bool norwegian)
    {
        var lines = new List<FirmwareLine>();
        int disks = s.Firmware.Count(f => f.Kind == "disk" && !string.IsNullOrWhiteSpace(f.Version));
        foreach (var item in s.Firmware)
        {
            if (string.IsNullOrWhiteSpace(item.Version)) continue;
            string version = item.Version.Trim();
            string name = (item.Name ?? "").Trim();
            string detail = (item.Detail ?? "").Trim();
            switch (item.Kind)
            {
                case "bios":
                {
                    string tip = norwegian ? "Systemfastvare slik Windows oppgir den." : "System firmware as Windows reports it.";
                    if (name.Length > 0) tip += "\n" + name;
                    if (detail.Length > 0)
                        tip += (norwegian ? "\nUtgitt: " : "\nReleased: ") + detail;
                    lines.Add(new FirmwareLine("BIOS", new Row(version, tip, true)));
                    break;
                }
                case "disk":
                {
                    string value = disks > 1 && name.Length > 0 ? name + " · " + version : version;
                    string tip = norwegian ? "Fastvare på den faste disken." : "Firmware on the fixed disk.";
                    if (name.Length > 0) tip += "\n" + name;
                    if (detail.Length > 0) tip += "\n" + detail;
                    lines.Add(new FirmwareLine(norwegian ? "Harddisk" : "Hard drive", new Row(value, tip, true)));
                    break;
                }
                case "tpm":
                {
                    string tip = norwegian ? "TPM-fastvare slik Windows oppgir den." : "TPM firmware as Windows reports it.";
                    if (detail.Length > 0) tip += "\n" + detail;
                    lines.Add(new FirmwareLine("TPM", new Row(version, tip, true)));
                    break;
                }
            }
        }

        if (lines.Count > 0) return lines;
        return new[]
        {
            new FirmwareLine(norwegian ? "Fastvare" : "Firmware", new Row(
                Unavailable(norwegian),
                norwegian
                    ? "Windows oppgir ingen BIOS-, disk- eller TPM-fastvare."
                    : "Windows reports no BIOS, disk, or TPM firmware.",
                false))
        };
    }

    private static Row DescribeMemory(Snapshot s, bool norwegian, CultureInfo culture)
    {
        long? total = s.MemoryInstalledBytes ?? s.MemoryVisibleBytes;
        if (s.MemoryUsedBytes is not long used || total is not long of || of <= 0 || used < 0)
            return new Row(Unavailable(norwegian), norwegian ? "Windows oppgir ikke minnebruken." : "Windows does not report memory use.", false);

        string value = FormatUsedOf(used, of, norwegian, culture);
        string tip;
        if (s.MemoryInstalledBytes is long installed)
        {
            tip = norwegian
                ? $"I bruk: {FormatSize(used, culture)}. Installert: {FormatSize(installed, culture)}."
                : $"In use: {FormatSize(used, culture)}. Installed: {FormatSize(installed, culture)}.";
            if (s.MemoryVisibleBytes is long visible)
                tip += norwegian
                    ? $" Tilgjengelig for Windows: {FormatSize(visible, culture)}."
                    : $" Usable by Windows: {FormatSize(visible, culture)}.";
        }
        else
        {
            tip = norwegian
                ? "PC-en oppgir ikke installert minne. Totalen er minnet Windows kan bruke."
                : "The PC does not report installed memory. The total is the memory Windows can use.";
        }
        return new Row(value, tip, true);
    }

    private static Row DescribeStorage(Snapshot s, bool norwegian, CultureInfo culture)
    {
        if (s.Drives.Count == 0)
            return new Row(Unavailable(norwegian), norwegian ? "Fant ingen lokale disker." : "No local drives were found.", false);

        long total = s.Drives.Sum(d => d.TotalBytes);
        long used = s.Drives.Sum(d => d.UsedBytes);
        string each = string.Join("\n", s.Drives.Select(d => $"{d.Name} {FormatUsedOf(d.UsedBytes, d.TotalBytes, norwegian, culture)}"));
        string tip = (norwegian ? "Faste lokale disker:\n" : "Fixed local drives:\n") + each;
        return new Row(FormatUsedOf(used, total, norwegian, culture), tip, true);
    }

    private static Row DescribeFan(Snapshot s, bool norwegian)
    {
        var fans = s.Fans.Where(f => f.Rpm >= 0).ToList();
        if (fans.Count == 0)
        {
            return new Row(Unavailable(norwegian), norwegian
                ? "Windows oppgir ingen viftehastighet på denne PC-en. Manglende vifteverdi er ikke en maskinvarefeil."
                : "Windows reports no fan speed on this PC. A missing fan reading is not a hardware fault.", false);
        }

        string value = string.Join(" · ", fans.Select(f => (string.IsNullOrWhiteSpace(f.Name) ? "Fan" : f.Name) + " " + f.Rpm + " RPM"));
        string tip = norwegian
            ? "Viftehastighet slik Windows oppgir den. Verdien er ikke beregnet."
            : "Fan speed as Windows reports it. The value is not estimated.";
        return new Row(value, tip, true);
    }

    private static Row DescribeCpuUsage(Snapshot s, bool norwegian, CultureInfo culture)
    {
        string? value = FormatCpuUsage(s, norwegian);
        if (value is null)
            return new Row(Unavailable(norwegian), norwegian ? "Windows oppgir ikke prosessorbruken." : "Windows does not report processor use.", false);
        return new Row(value, norwegian ? "Prosessorbruk fra to målinger i Windows." : "Processor use from two Windows samples.", true);
    }

    private static Row DescribeMemoryUsage(Snapshot s, bool norwegian, CultureInfo culture)
    {
        string? value = FormatMemoryUsage(s, norwegian);
        if (value is null)
            return new Row(Unavailable(norwegian), norwegian ? "Windows oppgir ikke minnebruken." : "Windows does not report memory use.", false);
        return new Row(value, norwegian ? "Minnebruk, brukt og totalt, slik Windows oppgir det." : "Memory use, used and total, as Windows reports it.", true);
    }

    internal static DriveUse? SystemDrive(Snapshot s) =>
        s.Drives.FirstOrDefault(d => d.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase))
        ?? s.Drives.FirstOrDefault();

    private static Row DescribeDiskUsage(Snapshot s, bool norwegian, CultureInfo culture)
    {
        string? value = FormatDiskUsage(s, norwegian);
        if (value is null)
            return new Row(Unavailable(norwegian), norwegian ? "Windows oppgir ikke diskbruken." : "Windows does not report disk use.", false);
        return new Row(value, norwegian ? "Brukt andel av systemdisken." : "Used share of the system disk.", true);
    }

    private static Row DescribeDiskSpace(Snapshot s, bool norwegian, CultureInfo culture)
    {
        string? value = FormatDiskSpace(s, norwegian);
        if (value is null)
            return new Row(Unavailable(norwegian), norwegian ? "Windows oppgir ikke ledig diskplass." : "Windows does not report free disk space.", false);
        return new Row(value, norwegian ? "Ledig og total plass på systemdisken." : "Available and total space on the system disk.", true);
    }

    private static Row DescribeCpuTemperature(Snapshot s, bool norwegian, CultureInfo culture)
    {
        var plausible = s.ThermalZones.Where(z => IsPlausibleTemperature(z.Celsius)).ToList();
        var zone = PickCpuZone(plausible);
        if (zone is null)
        {
            return new Row(Unavailable(norwegian), norwegian
                ? "Windows oppgir ingen termisk sone (ACPI) på denne PC-en. Å lese prosessorens egen sensor krever en kjernedriver, og Update Express installerer ingen."
                : "Windows reports no ACPI thermal zone on this PC. Reading the processor's own sensor needs a kernel driver, and Update Express installs none.", false);
        }

        string value = FormatCelsius(zone.Celsius, culture) + (norwegian ? " (termisk sone)" : " (thermal zone)");
        string tip = norwegian
            ? $"Kilde: ACPI termisk sone {zone.Name}, slik Windows oppgir den. Dette er ikke en måling per kjerne."
            : $"Source: ACPI thermal zone {zone.Name}, as Windows reports it. This is not a per-core reading.";
        if (plausible.Count > 1)
        {
            tip += (norwegian ? "\nAlle soner:\n" : "\nAll zones:\n") +
                   string.Join("\n", plausible.Select(z => $"{z.Name}: {FormatCelsius(z.Celsius, culture)}"));
        }
        return new Row(value, tip, true);
    }

    private static Row DescribeGpuTemperature(Snapshot s, bool norwegian, CultureInfo culture)
    {
        var reporting = s.GpuAdapters
            .Where(a => a.Celsius is double c && IsPlausibleTemperature(c))
            .OrderByDescending(a => a.Celsius)
            .ToList();
        if (reporting.Count == 0)
        {
            string names = string.Join(", ", s.GpuAdapters.Select(a => a.Name).Where(n => n.Length > 0).Distinct());
            string tip = norwegian
                ? "Skjermdriveren oppgir ingen temperatur til Windows. Det er vanlig for integrert grafikk og enkle skjermdrivere."
                : "The graphics driver reports no temperature to Windows. That is common for integrated graphics and basic display drivers.";
            if (names.Length > 0) tip += "\n" + names;
            return new Row(Unavailable(norwegian), tip, false);
        }

        string source = norwegian
            ? "Kilde: skjermdriveren, slik Windows oppgir den."
            : "Source: the graphics driver, as Windows reports it.";
        string list = string.Join("\n", reporting.Select(a => $"{(a.Name.Length > 0 ? a.Name : "GPU")}: {FormatCelsius(a.Celsius!.Value, culture)}"));
        return new Row(FormatCelsius(reporting[0].Celsius!.Value, culture), source + "\n" + list, true);
    }

    /// <summary>A zone named for the CPU when there is one, otherwise the hottest zone.</summary>
    internal static ThermalZone? PickCpuZone(IReadOnlyList<ThermalZone> zones)
    {
        if (zones.Count == 0) return null;
        var named = zones.Where(z => z.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase)).ToList();
        return (named.Count > 0 ? named : zones).OrderByDescending(z => z.Celsius).First();
    }

    /// <summary>Above freezing and below 130 °C; anything else is a sensor that is not connected.</summary>
    internal static bool IsPlausibleTemperature(double celsius) => celsius > 0 && celsius < 130;

    internal static double TenthsOfKelvinToCelsius(long tenthsOfKelvin) => tenthsOfKelvin / 10.0 - 273.15;

    internal static string FormatCelsius(double celsius, CultureInfo culture) =>
        Math.Round(celsius, MidpointRounding.AwayFromZero).ToString("0", culture) + " °C";

    /// <summary>The processor name with its speed, unless the name already carries one.</summary>
    internal static string FormatProcessor(string? name, int? mhz, CultureInfo culture)
    {
        string text = Regex.Replace(name ?? "", @"\s+", " ").Trim();
        if (text.Length == 0) return "";
        if (mhz is not int speed || speed <= 0) return text;
        if (Regex.IsMatch(text, @"\d\s*[GM]Hz", RegexOptions.IgnoreCase)) return text;
        return text + " @ " + (speed / 1000.0).ToString("0.00", culture) + " GHz";
    }

    /// <summary>Binary units, as File Explorer shows them.</summary>
    internal static string FormatSize(long bytes, CultureInfo culture)
    {
        const double Gb = 1L << 30;
        if (bytes < 0) bytes = 0;
        double gb = bytes / Gb;
        if (gb >= 1024) return (gb / 1024).ToString("0.##", culture) + " TB";
        if (gb >= 100) return Math.Round(gb).ToString("0", culture) + " GB";
        if (gb >= 1) return gb.ToString("0.#", culture) + " GB";
        return Math.Round(bytes / (double)(1L << 20)).ToString("0", culture) + " MB";
    }

    internal static string FormatUsedOf(long used, long total, bool norwegian, CultureInfo culture) =>
        FormatSize(used, culture) + (norwegian ? " brukt av " : " used of ") + FormatSize(total, culture);

    internal static CultureInfo DisplayCulture(bool norwegian) =>
        norwegian ? CultureInfo.GetCultureInfo("nb-NO") : CultureInfo.InvariantCulture;

    /// <summary>Same memory-usage text shown on This PC, the health view, and the PDF.</summary>
    internal static string? FormatMemoryUsage(Snapshot s, bool norwegian)
    {
        long? total = s.MemoryInstalledBytes ?? s.MemoryVisibleBytes;
        if (s.MemoryUsedBytes is not long used || total is not long of || of <= 0 || used < 0)
            return null;
        var culture = DisplayCulture(norwegian);
        double percent = used * 100.0 / of;
        return percent.ToString("0", culture) + " % · " + FormatUsedOf(used, of, norwegian, culture);
    }

    /// <summary>Same free-and-total disk text shown on This PC, the health view, and the PDF.</summary>
    internal static string? FormatDiskSpace(Snapshot s, bool norwegian)
    {
        var drive = SystemDrive(s);
        if (drive is null || drive.TotalBytes <= 0) return null;
        var culture = DisplayCulture(norwegian);
        long free = Math.Max(0, drive.TotalBytes - drive.UsedBytes);
        return drive.Name + " " + FormatSize(free, culture) + (norwegian ? " ledig av " : " free of ") + FormatSize(drive.TotalBytes, culture);
    }

    internal static string? FormatDiskUsage(Snapshot s, bool norwegian)
    {
        var drive = SystemDrive(s);
        if (drive is null || drive.TotalBytes <= 0) return null;
        double percent = drive.UsedBytes * 100.0 / drive.TotalBytes;
        return drive.Name + " " + percent.ToString("0", DisplayCulture(norwegian)) + " %";
    }

    internal static string? FormatCpuUsage(Snapshot s, bool norwegian)
    {
        if (s.CpuUsagePercent is not double usage || usage < 0 || usage > 100) return null;
        return usage.ToString("0", DisplayCulture(norwegian)) + " %";
    }

    private static T? Try<T>(Func<T?> read)
    {
        try { return read(); }
        catch { return default; }
    }

    private static string? ReadProcessorName()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return key?.GetValue("ProcessorNameString") as string;
    }

    private static int? ReadProcessorMhz()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return key?.GetValue("~MHz") as int?;
    }

    private static long? ReadInstalledMemory() =>
        GetPhysicallyInstalledSystemMemory(out long kilobytes) && kilobytes > 0 ? kilobytes * 1024 : null;

    private static (long Total, long Used)? ReadMemoryStatus()
    {
        var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref status) || status.ullTotalPhys == 0) return null;
        return ((long)status.ullTotalPhys, (long)(status.ullTotalPhys - status.ullAvailPhys));
    }

    private static (double First, double Second)? ReadCpuUsage()
    {
        try
        {
            using var counter = new PerformanceCounter("Processor", "% Processor Time", "_Total", readOnly: true);
            counter.NextValue();
            Thread.Sleep(400);
            float first = counter.NextValue();
            Thread.Sleep(400);
            float second = counter.NextValue();
            if (float.IsNaN(first) || float.IsNaN(second)) return null;
            return (Math.Clamp(first, 0, 100), Math.Clamp(second, 0, 100));
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<FanReading> ReadFans()
    {
        var fans = new List<FanReading>();
        foreach (var adapter in Try(ReadGpuAdapters) ?? Array.Empty<GpuAdapter>())
        {
            if (adapter.FanRpm is int rpm && rpm > 0)
                fans.Add(new FanReading(string.IsNullOrWhiteSpace(adapter.Name) ? "GPU" : adapter.Name, rpm));
        }

        try
        {
            string? json = RunFanQuery();
            if (!string.IsNullOrWhiteSpace(json))
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var elements = root.ValueKind == JsonValueKind.Array
                    ? root.EnumerateArray().ToArray()
                    : root.ValueKind == JsonValueKind.Object ? new[] { root } : Array.Empty<JsonElement>();
                foreach (var fan in elements)
                {
                    if (fan.ValueKind != JsonValueKind.Object) continue;
                    if (!fan.TryGetProperty("Rpm", out var rpmValue)) continue;
                    int? rpm = rpmValue.ValueKind == JsonValueKind.Number && rpmValue.TryGetInt32(out int number) ? number : null;
                    if (rpm is not int speed || speed < 0) continue;
                    string name = JsonText(fan, "Name");
                    fans.Add(new FanReading(string.IsNullOrWhiteSpace(name) ? "Fan" : name.Trim(), speed));
                }
            }
        }
        catch { }

        return fans;
    }

    private static string? RunFanQuery()
    {
        const string script = """
            $ErrorActionPreference='SilentlyContinue'
            @(Get-CimInstance -ClassName Win32_Fan | ForEach-Object {
              $rpm = $_.DesiredSpeed
              if ($null -eq $rpm) { return }
              [pscustomobject]@{ Name = [string]$_.Name; Rpm = [int]$rpm }
            }) | ConvertTo-Json -Compress
            """;
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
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
                StandardOutputEncoding = System.Text.Encoding.UTF8
            }
        };
        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(8000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            return null;
        }
        string output = outputTask.GetAwaiter().GetResult();
        return process.ExitCode == 0 ? output : null;
    }

    private static IReadOnlyList<DriveUse> ReadDrives()
    {
        var drives = new List<DriveUse>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.TotalSize <= 0) continue;
                drives.Add(new DriveUse(drive.Name.TrimEnd('\\'), drive.TotalSize, drive.TotalSize - drive.TotalFreeSpace));
            }
            catch { }
        }
        return drives;
    }

    private static IReadOnlyList<FirmwareItem> ReadFirmware()
    {
        var items = new List<FirmwareItem>();
        try
        {
        string? json = RunFirmwareQuery();
        if (!string.IsNullOrWhiteSpace(json))
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string bios = JsonText(root, "Bios");
            if (bios.Length > 0)
                items.Add(new FirmwareItem("bios", JsonText(root, "BiosVendor"), bios.Trim(), JsonText(root, "BiosDate")));

            if (root.TryGetProperty("Disks", out var disks))
            {
                var elements = disks.ValueKind == JsonValueKind.Array
                    ? disks.EnumerateArray().ToArray()
                    : disks.ValueKind == JsonValueKind.Object ? new[] { disks } : Array.Empty<JsonElement>();
                foreach (var disk in elements)
                {
                    if (disk.ValueKind != JsonValueKind.Object) continue;
                    string model = JsonText(disk, "Model").Trim();
                    string firmware = JsonText(disk, "Firmware").Trim();
                    string media = JsonText(disk, "Media");
                    string iface = JsonText(disk, "Interface");
                    if (firmware.Length == 0 || !IsFixedDisk(model, media, iface)) continue;
                    string detail = string.Join(" · ", new[] { iface, media }.Where(s => s.Length > 0));
                    items.Add(new FirmwareItem("disk", model, firmware, detail));
                }
            }

            string tpm = JsonText(root, "Tpm").Trim();
            if (tpm.Length > 0)
                items.Add(new FirmwareItem("tpm", "", tpm, JsonText(root, "TpmSpec")));
        }
        }
        catch { /* registry BIOS below still applies */ }

        if (!items.Any(i => i.Kind == "bios"))
        {
            string registry = ReadBiosVersionFromRegistry();
            if (registry.Length > 0)
                items.Insert(0, new FirmwareItem("bios", "", registry, ""));
        }

        return items;
    }

    private static bool IsFixedDisk(string model, string media, string iface)
    {
        if (model.Contains("Virtual", StringComparison.OrdinalIgnoreCase)) return false;
        if (iface.Equals("USB", StringComparison.OrdinalIgnoreCase)) return false;
        if (media.Contains("Removable", StringComparison.OrdinalIgnoreCase)) return false;
        if (media.Contains("Fixed", StringComparison.OrdinalIgnoreCase)) return true;
        return iface.Equals("SCSI", StringComparison.OrdinalIgnoreCase) ||
               iface.Equals("IDE", StringComparison.OrdinalIgnoreCase) ||
               iface.Equals("SATA", StringComparison.OrdinalIgnoreCase) ||
               iface.Equals("NVMe", StringComparison.OrdinalIgnoreCase) ||
               iface.Equals("RAID", StringComparison.OrdinalIgnoreCase);
    }

    private static string ReadBiosVersionFromRegistry()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (key is null) return "";
            if (key.GetValue("BIOSVersion") is string version && version.Trim().Length > 0)
                return version.Trim();
            if (key.GetValue("SystemBiosVersion") is string[] lines)
            {
                string joined = string.Join(" ", lines.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
                if (joined.Length > 0) return joined;
            }
        }
        catch { }
        return "";
    }

    private static string? RunFirmwareQuery()
    {
        const string script = """
            $ErrorActionPreference='SilentlyContinue'
            $bios = Get-CimInstance -ClassName Win32_BIOS
            $date = ''
            if ($bios -and $bios.ReleaseDate) { $date = $bios.ReleaseDate.ToString('yyyy-MM-dd') }
            $disks = @(Get-CimInstance -ClassName Win32_DiskDrive | ForEach-Object {
              [pscustomobject]@{ Model=[string]$_.Model; Firmware=[string]$_.FirmwareRevision; Media=[string]$_.MediaType; Interface=[string]$_.InterfaceType }
            })
            $tpmVer = ''; $tpmSpec = ''
            try {
              $tpm = Get-CimInstance -Namespace 'root\cimv2\security\microsofttpm' -ClassName Win32_Tpm
              if ($tpm) { $tpmVer = [string]$tpm.ManufacturerVersion; $tpmSpec = [string]$tpm.SpecVersion }
            } catch {}
            [pscustomobject]@{
              Bios = if ($bios) { [string]$bios.SMBIOSBIOSVersion } else { '' }
              BiosVendor = if ($bios) { [string]$bios.Manufacturer } else { '' }
              BiosDate = $date
              Disks = $disks
              Tpm = $tpmVer
              TpmSpec = $tpmSpec
            } | ConvertTo-Json -Compress -Depth 4
            """;
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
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
                StandardOutputEncoding = System.Text.Encoding.UTF8
            }
        };
        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(12000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            return null;
        }
        string output = outputTask.GetAwaiter().GetResult();
        return process.ExitCode == 0 ? output : null;
    }

    private static string JsonText(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private const string ThermalCategory = "Thermal Zone Information";

    /// <summary>
    /// The ACPI thermal zones Windows publishes as performance counters. Readable without
    /// administrator rights. Many desktops and virtual machines have none.
    /// </summary>
    private static IReadOnlyList<ThermalZone> ReadThermalZones()
    {
        var zones = new List<ThermalZone>();
        if (!PerformanceCounterCategory.Exists(ThermalCategory)) return zones;
        var category = new PerformanceCounterCategory(ThermalCategory);
        foreach (string instance in category.GetInstanceNames())
        {
            double? celsius = ReadCounter("High Precision Temperature", instance) is long tenths && tenths > 0
                ? TenthsOfKelvinToCelsius(tenths)
                : ReadCounter("Temperature", instance) is long kelvin && kelvin > 0
                    ? kelvin - 273.15
                    : null;
            if (celsius is double value) zones.Add(new ThermalZone(instance, value));
        }
        return zones;
    }

    private static long? ReadCounter(string counter, string instance)
    {
        try
        {
            using var reader = new PerformanceCounter(ThermalCategory, counter, instance, readOnly: true);
            return reader.RawValue;
        }
        catch { return null; }
    }

    private const int KMTQAITYPE_ADAPTERREGISTRYINFO = 8;
    private const int KMTQAITYPE_ADAPTERTYPE = 15;
    private const int KMTQAITYPE_ADAPTERPERFDATA = 62;
    private const uint AdapterTypeSoftwareDevice = 0x4;
    private const int MaxAdapters = 16;

    /// <summary>
    /// What Task Manager shows as GPU temperature: the adapter performance data the graphics
    /// driver hands to Windows (WDDM 2.4 and later). Zero means the driver reports none.
    /// </summary>
    private static IReadOnlyList<GpuAdapter> ReadGpuAdapters()
    {
        var adapters = new List<GpuAdapter>();
        int infoSize = Marshal.SizeOf<D3DKMT_ADAPTERINFO>();
        IntPtr buffer = Marshal.AllocHGlobal(infoSize * MaxAdapters);
        try
        {
            var request = new D3DKMT_ENUMADAPTERS2 { NumAdapters = MaxAdapters, pAdapters = buffer };
            if (D3DKMTEnumAdapters2(ref request) != 0) return adapters;
            var seen = new HashSet<long>();
            for (int i = 0; i < request.NumAdapters && i < MaxAdapters; i++)
            {
                var info = Marshal.PtrToStructure<D3DKMT_ADAPTERINFO>(buffer + i * infoSize);
                try
                {
                    long luid = ((long)info.AdapterLuidHigh << 32) | info.AdapterLuidLow;
                    if (!seen.Add(luid)) continue;
                    uint? type = Query(info.hAdapter, KMTQAITYPE_ADAPTERTYPE, sizeof(uint), p => (uint?)Marshal.ReadInt32(p));
                    if (type is uint flags && (flags & AdapterTypeSoftwareDevice) != 0) continue;

                    string name = Query(info.hAdapter, KMTQAITYPE_ADAPTERREGISTRYINFO, 4 * 260 * sizeof(char),
                        p => Marshal.PtrToStringUni(p, 260)) ?? "";
                    int end = name.IndexOf('\0');
                    if (end >= 0) name = name[..end];

                    var perf = Query(info.hAdapter, KMTQAITYPE_ADAPTERPERFDATA, Marshal.SizeOf<D3DKMT_ADAPTER_PERFDATA>(),
                        p => (D3DKMT_ADAPTER_PERFDATA?)Marshal.PtrToStructure<D3DKMT_ADAPTER_PERFDATA>(p));
                    uint? deciCelsius = perf?.Temperature;
                    // WDDM uses 0 when the driver does not report fan speed. Do not invent a stopped fan from that zero.
                    int? fan = perf is { FanRPM: > 0 } reported ? (int)reported.FanRPM : null;
                    adapters.Add(new GpuAdapter(name.Trim(), deciCelsius is uint value && value > 0 ? value / 10.0 : null, fan));
                }
                finally
                {
                    var close = new D3DKMT_CLOSEADAPTER { hAdapter = info.hAdapter };
                    D3DKMTCloseAdapter(ref close);
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return adapters;
    }

    private static T? Query<T>(uint adapter, int type, int size, Func<IntPtr, T?> read)
    {
        IntPtr data = Marshal.AllocHGlobal(size);
        try
        {
            for (int i = 0; i < size; i++) Marshal.WriteByte(data, i, 0);
            var query = new D3DKMT_QUERYADAPTERINFO
            {
                hAdapter = adapter,
                Type = type,
                pPrivateDriverData = data,
                PrivateDriverDataSize = (uint)size
            };
            return D3DKMTQueryAdapterInfo(ref query) == 0 ? read(data) : default;
        }
        finally
        {
            Marshal.FreeHGlobal(data);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_ADAPTERINFO
    {
        public uint hAdapter;
        public uint AdapterLuidLow;
        public int AdapterLuidHigh;
        public uint NumOfSources;
        public int bPresentMoveRegionsPreferred;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_ENUMADAPTERS2
    {
        public uint NumAdapters;
        public IntPtr pAdapters;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_QUERYADAPTERINFO
    {
        public uint hAdapter;
        public int Type;
        public IntPtr pPrivateDriverData;
        public uint PrivateDriverDataSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_CLOSEADAPTER
    {
        public uint hAdapter;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_ADAPTER_PERFDATA
    {
        public uint PhysicalAdapterIndex;
        public ulong MemoryFrequency;
        public ulong MaxMemoryFrequency;
        public ulong MaxMemoryFrequencyOC;
        public ulong MemoryBandwidth;
        public ulong PCIEBandwidth;
        public uint FanRPM;
        public uint Power;
        /// <summary>Tenths of a degree Celsius.</summary>
        public uint Temperature;
        public byte PowerStateOverride;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicallyInstalledSystemMemory(out long totalMemoryInKilobytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTEnumAdapters2(ref D3DKMT_ENUMADAPTERS2 request);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTQueryAdapterInfo(ref D3DKMT_QUERYADAPTERINFO request);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTCloseAdapter(ref D3DKMT_CLOSEADAPTER request);
}
