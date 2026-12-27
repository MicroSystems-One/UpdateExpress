using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UpdateExpress.Services.Health;

/// <summary>
/// Compact, versioned health-report QR payload. The finished report shows this string as one QR.
/// Stored internet history is never read.
/// </summary>
internal static class HealthQrPayload
{
    internal const string Prefix = "UEHR1:";
    internal const int FormatVersion = 1;
    /// <summary>ISO/IEC 18004 version 40, ECC M, byte mode. Larger payloads omit internet details.</summary>
    internal const int ScannableByteLimit = 2331;

    private static readonly Regex PercentPattern = new(@"(-?\d+(?:[.,]\d+)?)\s*%", RegexOptions.CultureInvariant);
    private static readonly Regex CelsiusPattern = new(@"(-?\d+(?:[.,]\d+)?)\s*°\s*C", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex RaidToken = new(@"\bRAID\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    internal static string Build(HealthAssessmentSnapshot snapshot, bool includeIdentifyingInformation)
    {
        string withInternet = Serialize(snapshot, includeIdentifyingInformation, includeInternet: true);
        if (Encoding.UTF8.GetByteCount(withInternet) <= ScannableByteLimit)
            return withInternet;
        return Serialize(snapshot, includeIdentifyingInformation, includeInternet: false);
    }

    internal static string Serialize(
        HealthAssessmentSnapshot snapshot,
        bool includeIdentifyingInformation,
        bool includeInternet)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", FormatVersion);
            writer.WriteString("reportId", snapshot.ReportId ?? "");
            writer.WriteString("generatedAt", snapshot.GeneratedAt.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture));
            writer.WriteString("appVersion", snapshot.AppVersion ?? "");
            if (includeIdentifyingInformation)
                WriteIdentity(writer, snapshot.Identity);

            WriteOptionalString(writer, "operatingSystem", Present(snapshot.Identity.WindowsVersion));
            if (WindowsServer(snapshot.Identity.WindowsVersion) is bool windowsServer)
                writer.WriteBoolean("windowsServer", windowsServer);

            WriteOptionalString(writer, "biosVersion", Present(snapshot.Hardware?.BiosVersion));
            if (RaidFound(snapshot) is bool raidFound)
                writer.WriteBoolean("raidFound", raidFound);

            if (snapshot.Score.SystemHealthScore is int score)
                writer.WriteNumber("systemHealthScore", score);
            else
                writer.WriteNull("systemHealthScore");

            writer.WriteNumber("coveragePercent", (int)Math.Round(snapshot.Score.CoveragePercent));
            writer.WriteNumber("completedCount", snapshot.Score.CompletedCount);
            writer.WriteNumber("relevantCount", snapshot.Score.RelevantCount);
            writer.WriteString("overallStatus", snapshot.Score.OverallStatus.ToString());

            WriteMeasured(writer, snapshot);
            WriteSecurity(writer, snapshot);

            writer.WriteStartArray("categories");
            foreach (var category in snapshot.Score.Categories)
            {
                writer.WriteStartObject();
                writer.WriteString("id", category.Category.ToString());
                if (category.Score is int categoryScore)
                    writer.WriteNumber("score", categoryScore);
                else
                    writer.WriteNull("score");
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("checks");
            foreach (var check in snapshot.Checks)
            {
                writer.WriteStartArray();
                writer.WriteStringValue(check.Id);
                writer.WriteStringValue(check.Status.ToString());
                writer.WriteEndArray();
            }
            writer.WriteEndArray();

            if (includeInternet && snapshot.Internet is { } internet)
                WriteInternet(writer, internet);

            writer.WriteEndObject();
        }

        return Prefix + Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteIdentity(Utf8JsonWriter writer, HealthMachineIdentity identity)
    {
        WriteOptionalString(writer, "deviceName", Present(identity.DeviceName));
        WriteOptionalString(writer, "serialNumber", Present(identity.SerialNumber));
        WriteOptionalString(writer, "manufacturer", Present(identity.Manufacturer));
        WriteOptionalString(writer, "productNumber", Present(identity.ProductNumber));
        WriteOptionalString(writer, "model", Present(identity.Model));
        WriteOptionalString(writer, "ipAddress", Present(identity.LocalIp));
    }

    private static void WriteMeasured(Utf8JsonWriter writer, HealthAssessmentSnapshot snapshot)
    {
        var hardware = snapshot.Hardware;
        WriteOptionalNumber(writer, "cpuTempC", hardware?.CpuTemperatureC ?? CheckCelsius(snapshot, "hw-cpu-temp"));
        WriteOptionalNumber(writer, "gpuTempC", hardware?.GpuTemperatureC ?? CheckCelsius(snapshot, "hw-gpu-temp"));
        WriteOptionalNumber(writer, "diskTempC", DiskTemperature(hardware) ?? CheckCelsius(snapshot, "disk"));
        WriteOptionalNumber(writer, "cpuUsagePercent", hardware?.CpuUsagePercent ?? CheckPercent(snapshot, "hw-cpu-usage"));
        WriteOptionalNumber(writer, "memoryUsagePercent", MemoryUsagePercent(hardware) ?? CheckPercent(snapshot, "hw-memory-usage"));
        WriteOptionalNumber(writer, "diskUsagePercent", DiskUsagePercent(snapshot));
        WriteOptionalNumber(writer, "diskFreePercent", DiskFreePercent(snapshot));
        WriteOptionalString(writer, "windowsUpdateResult", CheckMeasured(snapshot, "windows-updates"));
        WriteOptionalString(writer, "driverFirmwareResult", CheckMeasured(snapshot, "driver-updates"));
    }

    private static void WriteSecurity(Utf8JsonWriter writer, HealthAssessmentSnapshot snapshot)
    {
        var security = snapshot.Security;
        WriteOptionalString(writer, "antivirusProduct", Present(security?.AntivirusProduct) ?? AntivirusProductFromCheck(snapshot));
        if (security?.SignatureUpdated is DateTime updated)
        {
            writer.WriteBoolean("antivirusUpdatedToday", updated.Date == snapshot.GeneratedAt.Date);
            writer.WriteString("antivirusUpdatedAt", updated.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture));
        }

        WriteOptionalString(writer, "firewallStatus", FirewallStatus(snapshot));
    }

    private static void WriteInternet(Utf8JsonWriter writer, HealthInternetSnapshot internet)
    {
        var assessment = internet.Assessment;
        writer.WriteStartObject("internet");
        writer.WriteNumber("score", assessment.Score);
        writer.WriteString("status", assessment.StatusKey ?? "");
        WriteNullableNumber(writer, "downloadMbps", assessment.DownloadMbps);
        WriteNullableNumber(writer, "uploadMbps", assessment.UploadMbps);
        WriteNullableNumber(writer, "idlePingMs", assessment.IdlePingMs);
        WriteNullableNumber(writer, "downloadLatencyMs", assessment.DownloadLatencyMs);
        WriteNullableNumber(writer, "uploadLatencyMs", assessment.UploadLatencyMs);
        WriteNullableNumber(writer, "jitterMs", assessment.JitterMs);
        WriteNullableNumber(writer, "lossPercent", assessment.LossPercent);
        writer.WriteNumber("disconnectCount", assessment.DisconnectCount);
        writer.WriteNumber("spikeCount", assessment.SpikeCount);
        writer.WriteNumber("employeeCount", assessment.EmployeeCount);
        writer.WriteString("measuredAt", internet.MeasuredAt.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture));
        writer.WriteEndObject();
    }

    private static void WriteNullableNumber(Utf8JsonWriter writer, string name, double? value)
    {
        if (value is double number)
            writer.WriteNumber(name, number);
        else
            writer.WriteNull(name);
    }

    private static void WriteOptionalString(Utf8JsonWriter writer, string name, string? value)
    {
        if (Present(value) is string text)
            writer.WriteString(name, text);
    }

    private static void WriteOptionalNumber(Utf8JsonWriter writer, string name, double? value)
    {
        if (value is double number && !double.IsNaN(number) && !double.IsInfinity(number))
            writer.WriteNumber(name, number);
    }

    private static string? Present(string? value)
    {
        string text = (value ?? "").Trim();
        if (text.Length == 0 || text == HealthReportPrivacy.Redacted)
            return null;
        return text;
    }

    private static bool? WindowsServer(string? windowsVersion)
    {
        string? os = Present(windowsVersion);
        if (os is null)
            return null;
        return os.Contains("Server", StringComparison.OrdinalIgnoreCase);
    }

    private static bool? RaidFound(HealthAssessmentSnapshot snapshot)
    {
        bool inspected = false;
        if (snapshot.Hardware?.Storage is { Count: > 0 } storage)
        {
            inspected = true;
            foreach (var disk in storage)
            {
                if (HasRaid(disk.BusType) || HasRaid(disk.MediaType) || HasRaid(disk.Name) || HasRaid(disk.Model))
                    return true;
            }
        }

        if (snapshot.HardwareReading?.Firmware is { Count: > 0 } firmware)
        {
            foreach (var item in firmware)
            {
                if (!string.Equals(item.Kind, "disk", StringComparison.OrdinalIgnoreCase))
                    continue;
                inspected = true;
                if (HasRaid(item.Detail) || HasRaid(item.Name))
                    return true;
            }
        }

        return inspected ? false : null;
    }

    private static bool HasRaid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && RaidToken.IsMatch(value);

    private static double? DiskTemperature(HealthHardwareSnapshot? hardware)
    {
        if (hardware?.Storage is not { Count: > 0 } storage)
            return null;
        double? hottest = null;
        foreach (var disk in storage)
        {
            if (disk.TemperatureC is not double temp)
                continue;
            if (hottest is null || temp > hottest)
                hottest = temp;
        }
        return hottest;
    }

    private static double? MemoryUsagePercent(HealthHardwareSnapshot? hardware)
    {
        if (hardware?.MemoryUsedBytes is long used && hardware.MemoryTotalBytes is long total && total > 0 && used >= 0)
            return used * 100.0 / total;
        return null;
    }

    /// <summary>
    /// System-volume usage from DriveInfo. Physical-disk totals on the hardware snapshot
    /// mix disk size with volume free space and are not used here.
    /// </summary>
    private static double? DiskUsagePercent(HealthAssessmentSnapshot snapshot)
    {
        if (SystemVolume(snapshot.HardwareReading) is { TotalBytes: > 0 } volume)
            return volume.UsedBytes * 100.0 / volume.TotalBytes;
        return CheckPercent(snapshot, "hw-disk-usage");
    }

    private static double? DiskFreePercent(HealthAssessmentSnapshot snapshot)
    {
        if (SystemVolume(snapshot.HardwareReading) is { TotalBytes: > 0 } volume)
            return Math.Max(0, volume.TotalBytes - volume.UsedBytes) * 100.0 / volume.TotalBytes;
        return CheckPercent(snapshot, "hw-disk-space");
    }

    private static PcHardwareReader.DriveUse? SystemVolume(PcHardwareReader.Snapshot? hardware) =>
        hardware?.Drives.FirstOrDefault(d => d.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase))
        ?? hardware?.Drives.FirstOrDefault();

    private static string? CheckMeasured(HealthAssessmentSnapshot snapshot, string id)
    {
        var check = snapshot.Checks.FirstOrDefault(c => c.Id == id);
        return check is null ? null : Present(check.MeasuredValue);
    }

    private static double? CheckCelsius(HealthAssessmentSnapshot snapshot, string id) =>
        ParseNumber(CheckMeasured(snapshot, id), CelsiusPattern);

    private static double? CheckPercent(HealthAssessmentSnapshot snapshot, string id) =>
        ParseNumber(CheckMeasured(snapshot, id), PercentPattern);

    private static double? ParseNumber(string? text, Regex pattern)
    {
        if (text is null)
            return null;
        var match = pattern.Match(text);
        if (!match.Success)
            return null;
        return double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? value
            : null;
    }

    private static string? AntivirusProductFromCheck(HealthAssessmentSnapshot snapshot)
    {
        string? measured = CheckMeasured(snapshot, "sec-antivirus");
        if (measured is null)
            return null;
        // Defender stores the signature version here. A product name is only useful when it is not a version or a status key.
        if (measured.Equals("Updated", StringComparison.OrdinalIgnoreCase)
            || measured.Equals("Off", StringComparison.OrdinalIgnoreCase)
            || measured.Contains("protection", StringComparison.OrdinalIgnoreCase)
            || measured.Any(char.IsDigit) && measured.Contains('.'))
            return null;
        return measured;
    }

    private static string? FirewallStatus(HealthAssessmentSnapshot snapshot)
    {
        if (snapshot.Security?.FirewallProfiles is { Count: > 0 } profiles)
            return Present(HealthStatusAssessor.AssessFirewall(profiles).StatusKey);

        string? measured = CheckMeasured(snapshot, "firewall");
        if (measured is "On" or "Firewall off" or "Partially verified" or "Unknown")
            return measured;

        var check = snapshot.Checks.FirstOrDefault(c => c.Id == "firewall");
        return check?.Status switch
        {
            HealthCheckStatus.Healthy => "On",
            HealthCheckStatus.Critical => "Firewall off",
            HealthCheckStatus.Warning => "Partially verified",
            HealthCheckStatus.NotAvailable => "Unknown",
            _ => null
        };
    }
}
