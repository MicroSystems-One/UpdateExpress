using System.Globalization;

namespace UpdateExpress.Services;

/// <summary>
/// Formats live CPU, memory, and system-drive readings for the Your computer dashboard.
/// Missing Windows values stay unavailable; nothing is estimated.
/// </summary>
internal static class YourComputerPresentation
{
    internal sealed record Dashboard(
        string StatusLine,
        string CpuValue,
        bool CpuAvailable,
        double? CpuPercent,
        string MemoryValue,
        bool MemoryAvailable,
        double? MemoryUsedRatio,
        string StorageValue,
        bool StorageAvailable,
        double? StorageUsedRatio,
        string LatestCpu,
        string LatestMemory,
        string ScoreValue,
        string ScoreDetail,
        bool ScoreAvailable,
        string ScoreColorHex);

    internal static Dashboard FromSnapshot(
        PcHardwareReader.Snapshot snapshot,
        bool norwegian,
        int? healthScore)
    {
        string none = PcHardwareReader.Unavailable(norwegian);
        var culture = PcHardwareReader.DisplayCulture(norwegian);

        string? cpu = PcHardwareReader.FormatCpuUsage(snapshot, norwegian);
        string memoryText = FormatMemory(snapshot, norwegian, culture);
        string storageText = FormatFreeStorage(snapshot, norwegian, culture);
        string? memory = memoryText.Length == 0 ? null : memoryText;
        string? storage = storageText.Length == 0 ? null : storageText;

        return new Dashboard(
            StatusLine: StatusLine(cpu, memory, storage, norwegian, none),
            CpuValue: cpu ?? none,
            CpuAvailable: cpu is not null,
            CpuPercent: cpu is null ? null : snapshot.CpuUsagePercent,
            MemoryValue: memory ?? none,
            MemoryAvailable: memory is not null,
            MemoryUsedRatio: MemoryUsedRatio(snapshot),
            StorageValue: storage ?? none,
            StorageAvailable: storage is not null,
            StorageUsedRatio: StorageUsedRatio(snapshot),
            LatestCpu: cpu ?? none,
            LatestMemory: memory ?? none,
            ScoreValue: ScoreValue(healthScore, norwegian),
            ScoreDetail: ScoreDetail(healthScore, norwegian),
            ScoreAvailable: healthScore is int,
            ScoreColorHex: ScoreColor(healthScore));
    }

    internal static string FormatMemory(PcHardwareReader.Snapshot snapshot, bool norwegian, CultureInfo? culture = null)
    {
        culture ??= PcHardwareReader.DisplayCulture(norwegian);
        long? total = snapshot.MemoryInstalledBytes ?? snapshot.MemoryVisibleBytes;
        if (snapshot.MemoryUsedBytes is not long used || total is not long of || of <= 0 || used < 0)
            return "";
        return PcHardwareReader.FormatUsedOf(used, of, norwegian, culture);
    }

    internal static string FormatFreeStorage(PcHardwareReader.Snapshot snapshot, bool norwegian, CultureInfo? culture = null)
    {
        culture ??= PcHardwareReader.DisplayCulture(norwegian);
        var drive = PcHardwareReader.SystemDrive(snapshot);
        if (drive is null || drive.TotalBytes <= 0) return "";
        long free = Math.Max(0, drive.TotalBytes - drive.UsedBytes);
        return PcHardwareReader.FormatSize(free, culture)
            + (norwegian ? " ledig på " : " free on ")
            + drive.Name;
    }

    private static string StatusLine(string? cpu, string? memory, string? storage, bool norwegian, string none)
    {
        var parts = new List<string>();
        if (cpu is not null)
            parts.Add((norwegian ? "CPU " : "CPU ") + cpu);
        if (memory is not null)
            parts.Add((norwegian ? "Minne " : "Memory ") + memory);
        if (storage is not null)
            parts.Add(storage);
        return parts.Count == 0 ? none : string.Join(" · ", parts);
    }

    private static double? MemoryUsedRatio(PcHardwareReader.Snapshot snapshot)
    {
        long? total = snapshot.MemoryInstalledBytes ?? snapshot.MemoryVisibleBytes;
        if (snapshot.MemoryUsedBytes is not long used || total is not long of || of <= 0 || used < 0)
            return null;
        return Math.Clamp(used / (double)of, 0, 1);
    }

    private static double? StorageUsedRatio(PcHardwareReader.Snapshot snapshot)
    {
        var drive = PcHardwareReader.SystemDrive(snapshot);
        if (drive is null || drive.TotalBytes <= 0) return null;
        return Math.Clamp(drive.UsedBytes / (double)drive.TotalBytes, 0, 1);
    }

    private static string ScoreValue(int? healthScore, bool norwegian) =>
        healthScore is int score
            ? score.ToString(CultureInfo.InvariantCulture)
            : (norwegian ? "Ikke kontrollert ennå" : "Not checked yet");

    private static string ScoreDetail(int? healthScore, bool norwegian)
    {
        if (healthScore is not int score)
            return norwegian
                ? "Kjør helsesjekken for å se den eksisterende totalscoren."
                : "Run the health check to see the existing overall score.";
        var classification = Health.HealthScoreCalculator.Classify(score);
        return AppLanguage.ForLanguage(
            Health.HealthStatusPresentation.ClassificationKey(classification),
            norwegian ? "no" : "en");
    }

    private static string ScoreColor(int? healthScore)
    {
        if (healthScore is not int score) return "#8A8A8A";
        return Health.HealthScoreCalculator.Classify(score) switch
        {
            Health.HealthClassification.Optimal or Health.HealthClassification.Good => "#107C41",
            Health.HealthClassification.FollowUp => "#CA5010",
            Health.HealthClassification.ActionRequired or Health.HealthClassification.Critical => "#C42B1C",
            _ => "#8A8A8A"
        };
    }
}
