using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UpdateExpress.Models;

namespace UpdateExpress.Services;

/// <summary>
/// Clears a failed last-maintenance status when History later records every
/// update that caused that failure as successfully installed.
/// </summary>
internal static class MaintenanceFailureRecovery
{
    private static readonly Regex KbPattern = new(@"KB\d{5,9}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// True only when the last finished run failed because of specific updates,
    /// the run itself completed, and History shows every one of those updates as
    /// successfully installed after the failure.
    /// </summary>
    internal static bool RecoveredByHistory(UnattendedUntilClearState state, IReadOnlyList<UpdateEntry>? history)
    {
        if (state.CompletedAt is null) return false;
        if (string.Equals(state.Phase, "stopped", StringComparison.OrdinalIgnoreCase)) return false;
        if (UnattendedUntilClear.LastFinishedFailed(state) is not true) return false;
        return AllFailedUpdatesSucceeded(state.Failed, history);
    }

    /// <summary>
    /// Every failed maintenance item must match a successful History row for the
    /// same update. An empty failure list is not a recovery.
    /// </summary>
    internal static bool AllFailedUpdatesSucceeded(
        IReadOnlyList<UnattendedRunItem>? failed,
        IReadOnlyList<UpdateEntry>? history)
    {
        if (failed is null || failed.Count == 0) return false;
        if (history is null || history.Count == 0) return false;

        foreach (var item in failed)
        {
            if (!history.Any(row => IsLaterSuccessFor(item, row)))
                return false;
        }

        return true;
    }

    internal static bool IsLaterSuccessFor(UnattendedRunItem failed, UpdateEntry history)
    {
        if (failed is null || history is null) return false;
        if (!history.IsHistorySuccessful) return false;
        if (!SameUpdate(failed, history)) return false;
        return SuccessIsLater(failed, history);
    }

    /// <summary>
    /// Same update when both records have an update id: only that id comparison.
    /// KB, Defender signature, and title are used only when an id is missing.
    /// </summary>
    internal static bool SameUpdate(UnattendedRunItem failed, UpdateEntry history)
    {
        bool failedHasId = !string.IsNullOrWhiteSpace(failed.Id);
        bool historyHasId = !string.IsNullOrWhiteSpace(history.UpdateId);
        if (failedHasId && historyHasId)
            return failed.Id.Equals(history.UpdateId, StringComparison.OrdinalIgnoreCase);

        return HistoryArchive.SameIdentity(AsHistoryIdentity(failed), history);
    }

    private static bool SuccessIsLater(UnattendedRunItem failed, UpdateEntry history)
    {
        DateTime? successAt = ReminderSchedule.TryParseDate(history.Date);
        if (successAt is null) return true;
        if (failed.At == default) return true;
        return successAt.Value >= failed.At;
    }

    private static UpdateEntry AsHistoryIdentity(UnattendedRunItem item)
    {
        string title = item.Title ?? "";
        return new UpdateEntry
        {
            UpdateId = item.Id ?? "",
            Title = title,
            KB = string.Join(", ", KbPattern.Matches(title).Select(match => match.Value.ToUpperInvariant()).Distinct())
        };
    }
}
