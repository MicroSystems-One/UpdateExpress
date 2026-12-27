using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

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
            {
                string device = snapshot.Identity.DeviceName ?? "";
                if (device.Length > 0 && device != HealthReportPrivacy.Redacted)
                    writer.WriteString("deviceName", device);

                string serial = (snapshot.Identity.SerialNumber ?? "").Trim();
                if (serial.Length > 0 && serial != HealthReportPrivacy.Redacted)
                    writer.WriteString("serialNumber", serial);
            }

            if (snapshot.Score.SystemHealthScore is int score)
                writer.WriteNumber("systemHealthScore", score);
            else
                writer.WriteNull("systemHealthScore");

            writer.WriteNumber("coveragePercent", (int)Math.Round(snapshot.Score.CoveragePercent));
            writer.WriteNumber("completedCount", snapshot.Score.CompletedCount);
            writer.WriteNumber("relevantCount", snapshot.Score.RelevantCount);
            writer.WriteString("overallStatus", snapshot.Score.OverallStatus.ToString());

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
}
