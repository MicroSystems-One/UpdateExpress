using System;
using System.Collections.Generic;
using System.Globalization;
using UpdateExpress.Models;

namespace UpdateExpress.Services;

/// <summary>An update or install the app already recorded as needing a restart.</summary>
internal sealed class RestartCauseRecord
{
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
}

/// <summary>
/// Collects restart causes the app already stored. Does not infer a cause from a
/// successful install that was never marked as needing a restart.
/// </summary>
internal static class RestartRequiredCauses
{
    internal static RestartCauseRecord[] Collect(
        IEnumerable<(string Title, string Note)>? driverHolds,
        IEnumerable<UpdateEntry>? oemHolds,
        IEnumerable<UnattendedRunItem>? successful,
        IEnumerable<UpdateEntry>? history,
        DateTime bootAt)
    {
        var causes = new List<RestartCauseRecord>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (driverHolds is not null)
        {
            foreach (var hold in driverHolds)
                Add(causes, seen, hold.Title, hold.Note);
        }

        if (oemHolds is not null)
        {
            foreach (var hold in oemHolds)
                Add(causes, seen, hold.Title, hold.KB);
        }

        if (successful is not null)
        {
            foreach (var item in successful)
            {
                // Successful items stay on the ledger after the restart that satisfied them.
                if (!RecordedAfterBoot(item.At, bootAt))
                    continue;
                if (!MentionsRestart(item.Detail) && !MentionsRestart(item.Source))
                    continue;
                Add(causes, seen, item.Title, item.Detail);
            }
        }

        if (history is not null)
        {
            foreach (var entry in history)
            {
                if (!RecordedAfterBoot(entry.Date, bootAt))
                    continue;
                if (!MentionsRestart(entry.Source) && !MentionsRestart(entry.Status) && !MentionsRestart(entry.StatusNote))
                    continue;
                Add(causes, seen, entry.Title, string.IsNullOrWhiteSpace(entry.KB) ? entry.StatusNote : entry.KB);
            }
        }

        return causes.ToArray();
    }

    internal static bool MentionsRestart(string? text)
    {
        string value = text ?? "";
        return value.Contains("Restart required", StringComparison.OrdinalIgnoreCase)
            || value.Contains("restart needed", StringComparison.OrdinalIgnoreCase)
            || value.Contains("omstart kreves", StringComparison.OrdinalIgnoreCase);
    }

    private static void Add(List<RestartCauseRecord> causes, HashSet<string> seen, string? title, string? detail)
    {
        string name = (title ?? "").Trim();
        if (name.Length == 0) return;
        if (!seen.Add(name)) return;
        causes.Add(new RestartCauseRecord { Title = name, Detail = (detail ?? "").Trim() });
    }

    private static bool RecordedAfterBoot(string? date, DateTime bootAt)
    {
        if (string.IsNullOrWhiteSpace(date)) return false;
        if (!DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var at)
            && !DateTime.TryParse(date, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out at))
            return false;
        return RecordedAfterBoot(at, bootAt);
    }

    private static bool RecordedAfterBoot(DateTime at, DateTime bootAt) =>
        at != default && at >= bootAt.AddMinutes(-2);
}
