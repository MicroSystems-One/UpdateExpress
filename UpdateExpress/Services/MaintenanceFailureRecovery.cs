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
    private static readonly Regex SignatureVersion = new(
        @"(?:versjon|version)\s+(?<version>\d+(?:\.\d+){2,3})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DefenderProduct = new(
        @"Microsoft Defender Antivirus|Windows Defender|System Center Endpoint Protection",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DefenderSignatureWording = new(
        @"Sikkerhetsintelligens|Sikkerhetsinnsikt|Sikkerhetsanalyse|Security intelligence|definition update",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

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
    /// Same update when both records have an update id: only that id comparison,
    /// except a later newer Microsoft Defender Antivirus signature of the same
    /// product, which recovers even when the ids differ. KB, Defender signature,
    /// and title are otherwise used only when an id is missing.
    /// </summary>
    internal static bool SameUpdate(UnattendedRunItem failed, UpdateEntry history)
    {
        bool failedHasId = !string.IsNullOrWhiteSpace(failed.Id);
        bool historyHasId = !string.IsNullOrWhiteSpace(history.UpdateId);
        if (failedHasId && historyHasId)
        {
            if (failed.Id.Equals(history.UpdateId, StringComparison.OrdinalIgnoreCase))
                return true;
            return NewerDefenderSignatureOfSameProduct(failed, history);
        }

        if (NewerDefenderSignatureOfSameProduct(failed, history))
            return true;

        return HistoryArchive.SameIdentity(AsHistoryIdentity(failed), history);
    }

    /// <summary>
    /// A failed Defender Antivirus signature is recovered by a later History
    /// success for a newer signature of the same product, even with a different id.
    /// </summary>
    private static bool NewerDefenderSignatureOfSameProduct(UnattendedRunItem failed, UpdateEntry history)
    {
        if (!IsDefenderAntivirusSignature(failed.Title, kb: null)) return false;
        if (!IsDefenderAntivirusSignature(history.Title, history.KB)) return false;

        string? failedProduct = ReadDefenderProduct(failed.Title);
        string? historyProduct = ReadDefenderProduct(history.Title);
        if (failedProduct is null || historyProduct is null) return false;
        if (!string.Equals(failedProduct, historyProduct, StringComparison.OrdinalIgnoreCase))
            return false;

        Version? failedVersion = ReadSignatureVersion(failed.Title);
        Version? historyVersion = ReadSignatureVersion(history.Title);
        if (failedVersion is null || historyVersion is null) return false;
        return historyVersion > failedVersion;
    }

    private static bool IsDefenderAntivirusSignature(string? title, string? kb)
    {
        bool hasDefenderKb = OperationalPriority.IsDefenderKb(kb) ||
                             KbPattern.Matches(title ?? "").Any(match =>
                                 match.Value.Equals("KB2267602", StringComparison.OrdinalIgnoreCase));
        if (!hasDefenderKb) return false;
        return DefenderSignatureWording.IsMatch(title ?? "") || DefenderProduct.IsMatch(title ?? "");
    }

    private static string? ReadDefenderProduct(string? title)
    {
        var match = DefenderProduct.Match(title ?? "");
        if (!match.Success) return null;
        string product = match.Value;
        // Windows Defender is the earlier name of Microsoft Defender Antivirus.
        if (product.Equals("Windows Defender", StringComparison.OrdinalIgnoreCase))
            return "Microsoft Defender Antivirus";
        return product;
    }

    private static Version? ReadSignatureVersion(string? title)
    {
        var match = SignatureVersion.Match(title ?? "");
        if (!match.Success) return null;
        string text = match.Groups["version"].Value;
        if (text.Count(c => c == '.') == 2) text += ".0";
        return Version.TryParse(text, out var version) ? version : null;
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
