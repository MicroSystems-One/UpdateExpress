using UpdateExpress.Services;

namespace UpdateExpress.Services.Health;

/// <summary>Formats one hardware snapshot the same way for the health rows and every PDF language.</summary>
internal static class HealthHardwareReadings
{
    internal static readonly string[] Ids =
    [
        "hw-cpu-temp", "hw-gpu-temp", "hw-fan", "hw-cpu-usage",
        "hw-memory-usage", "hw-disk-usage", "hw-disk-capacity"
    ];

    internal static bool IsLiveReading(string id) => Ids.Contains(id);

    /// <summary>The reading text, or empty when the check has no value. Status is shown separately.</summary>
    internal static string Value(HealthAssessmentSnapshot snapshot, string id, bool norwegian)
    {
        var check = snapshot.Checks.FirstOrDefault(c => c.Id == id);
        if (check is null || check.Status == HealthCheckStatus.NotAvailable || string.IsNullOrWhiteSpace(check.MeasuredValue))
            return "";

        var reading = snapshot.HardwareReading;
        if (reading is null) return check.MeasuredValue;

        return id switch
        {
            "hw-cpu-usage" => PcHardwareReader.FormatCpuUsage(reading, norwegian) ?? check.MeasuredValue,
            "hw-memory-usage" => PcHardwareReader.FormatMemoryUsage(reading, norwegian) ?? check.MeasuredValue,
            "hw-disk-usage" => PcHardwareReader.FormatDiskUsage(reading, norwegian) ?? check.MeasuredValue,
            "hw-disk-capacity" => PcHardwareReader.FormatDiskSpace(reading, norwegian) ?? check.MeasuredValue,
            _ => check.MeasuredValue
        };
    }

    internal static object[]? DetailArgs(HealthStatusItem item, HealthAssessmentSnapshot? snapshot, bool norwegian)
    {
        if (snapshot is null || !IsLiveReading(item.Id) || item.DetailArgs is not { Length: > 0 })
            return item.DetailArgs;
        string value = Value(snapshot, item.Id, norwegian);
        return value.Length == 0 ? item.DetailArgs : new object[] { value };
    }
}
