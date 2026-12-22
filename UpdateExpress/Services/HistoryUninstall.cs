using System.Runtime.InteropServices;
using UpdateExpress.Models;

namespace UpdateExpress.Services;

/// <summary>
/// One update Windows Update currently reports as installed.
/// <see cref="IsUninstallable"/> is Windows' own answer, not a History guess.
/// </summary>
internal sealed class InstalledWuaUpdate
{
    public string UpdateId { get; init; } = "";
    public string Title { get; init; } = "";
    public IReadOnlyList<string> Kbs { get; init; } = Array.Empty<string>();
    public bool IsUninstallable { get; init; }
}

internal sealed class InstalledWuaRead
{
    public bool Available { get; init; }
    public string Failure { get; init; } = "";
    public IReadOnlyList<InstalledWuaUpdate> Updates { get; init; } = Array.Empty<InstalledWuaUpdate>();

    internal static InstalledWuaRead Unavailable(string failure) => new()
    {
        Available = false,
        Failure = failure ?? ""
    };

    internal static InstalledWuaRead From(IReadOnlyList<InstalledWuaUpdate> updates) => new()
    {
        Available = true,
        Updates = updates ?? Array.Empty<InstalledWuaUpdate>()
    };
}

internal sealed class HistoryUninstallDecision
{
    public bool CanUninstall { get; init; }
    /// <summary>English UI key. Empty when uninstall may be offered.</summary>
    public string Reason { get; init; } = "";
    public string UpdateId { get; init; } = "";
    public string Title { get; init; } = "";
    public string Kb { get; init; } = "";
}

internal sealed class HistoryUninstallOutcome
{
    public bool Started { get; init; }
    public bool Succeeded { get; init; }
    public bool RebootRequired { get; init; }
    public string Message { get; init; } = "";
}

/// <summary>
/// Decides whether History may offer uninstall. Removal starts only through
/// <see cref="IHistoryUninstallRuntime.Uninstall"/> after the caller has confirmed.
/// </summary>
internal static class HistoryUninstall
{
    internal const string DefenderIntelligenceKb = "KB2267602";

    internal const string SelectOne =
        "Select one successful update in History to uninstall.";
    internal const string SelectOnlyOne =
        "Select only one History update to uninstall.";
    internal const string OnlySuccessful =
        "Only a successful History update can be uninstalled.";
    internal const string ProgramsUnsupported =
        "Windows Update Express cannot uninstall programs from History.";
    internal const string OemUnsupported =
        "This OEM driver was not installed through Windows Update, so Windows cannot uninstall it from History.";
    internal const string WindowsUnavailable =
        "Windows could not report whether this update can be uninstalled. Nothing was removed.";
    internal const string NotInstalled =
        "Windows does not currently list this update as installed, so it cannot be uninstalled.";
    internal const string DefenderCannot =
        "Windows cannot uninstall Microsoft Defender security intelligence updates.";
    internal const string WindowsCannot =
        "Windows reports that this update cannot be uninstalled.";
    internal const string ConfirmPrompt =
        "Uninstall this update?\n\n{0}\n{1}\n\nWindows reports that this update can be uninstalled. Removing it can require a restart. Windows Update Express will not restart the PC.\n\nUninstall now?";
    internal const string ConfirmCaption = "Uninstall update";
    internal const string Checking =
        "Checking whether Windows can uninstall this update…";
    internal const string Uninstalling =
        "Uninstalling the selected update…";
    internal const string Cancelled =
        "Uninstall was cancelled. Nothing was removed.";
    internal const string Succeeded =
        "Windows uninstalled the selected update.";
    internal const string SucceededRestart =
        "Windows uninstalled the selected update. A restart is required. Windows Update Express will not restart the PC.";
    internal const string Failed =
        "Windows did not uninstall the selected update.";
    internal const string Partial =
        "Windows reported a partial uninstall. The selected update may still be installed.";
    internal const string DetailsHint =
        "Use Uninstall update on the History tab. Windows Update Express offers removal only when Windows reports that this update can be uninstalled.";

    internal static HistoryUninstallDecision Evaluate(UpdateEntry? entry, InstalledWuaRead catalog)
    {
        if (entry is null)
            return Deny(SelectOne);
        if (!entry.IsHistorySuccessful)
            return Deny(OnlySuccessful);
        if (IsProgram(entry))
            return Deny(ProgramsUnsupported);
        if (IsOemDriver(entry))
            return Deny(OemUnsupported);
        if (catalog is null || !catalog.Available)
            return Deny(WindowsUnavailable);

        var match = FindInstalled(entry, catalog.Updates);
        if (match is null)
            return IsDefenderIntelligence(entry) ? Deny(DefenderCannot) : Deny(NotInstalled);
        if (!match.IsUninstallable)
            return IsDefenderIntelligence(entry) ? Deny(DefenderCannot) : Deny(WindowsCannot);

        return new HistoryUninstallDecision
        {
            CanUninstall = true,
            UpdateId = match.UpdateId,
            Title = string.IsNullOrWhiteSpace(entry.Title) ? match.Title : entry.Title,
            Kb = entry.KB ?? ""
        };
    }

    /// <summary>
    /// Starts removal only when Windows still reports the same update as uninstallable.
    /// The caller must already have confirmed. This method never invents a removal.
    /// </summary>
    internal static HistoryUninstallOutcome UninstallConfirmed(
        UpdateEntry entry,
        IHistoryUninstallRuntime runtime)
    {
        var catalog = runtime.ReadInstalled();
        var decision = Evaluate(entry, catalog);
        if (!decision.CanUninstall)
            return new HistoryUninstallOutcome { Message = decision.Reason };
        return runtime.Uninstall(decision.UpdateId);
    }

    internal static InstalledWuaUpdate? FindInstalled(UpdateEntry entry, IReadOnlyList<InstalledWuaUpdate> installed)
    {
        if (installed is null || installed.Count == 0) return null;

        if (!string.IsNullOrWhiteSpace(entry.UpdateId))
        {
            var byId = installed
                .Where(item => string.Equals(item.UpdateId, entry.UpdateId, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (byId.Count == 1) return byId[0];
            if (byId.Count > 1) return UniqueTitle(entry, byId);
            // A supplied identity that Windows no longer lists must not fall through
            // to another UpdateID that happens to share a KB or title.
            return null;
        }

        // Defender intelligence reuses KB2267602. A KB match would pick the wrong definition.
        if (IsDefenderIntelligence(entry))
            return UniqueTitle(entry, installed.Where(item => HasKb(item, DefenderIntelligenceKb)).ToList());

        var kbs = KbsOf(entry);
        if (kbs.Count == 1)
        {
            var byKb = installed.Where(item => HasKb(item, kbs.First())).ToList();
            if (byKb.Count == 1) return byKb[0];
            if (byKb.Count > 1) return UniqueTitle(entry, byKb);
        }

        return UniqueTitle(entry, installed);
    }

    internal static bool IsDefenderIntelligence(UpdateEntry entry) =>
        KbsOf(entry).Contains(DefenderIntelligenceKb);

    internal static bool IsProgram(UpdateEntry entry) =>
        string.Equals(entry.Category, "Application", StringComparison.OrdinalIgnoreCase)
        || (entry.Source ?? "").Contains("WinGet", StringComparison.OrdinalIgnoreCase);

    internal static bool IsOemDriver(UpdateEntry entry) =>
        (entry.Source ?? "").StartsWith("OEM", StringComparison.OrdinalIgnoreCase)
        || string.Equals(entry.KB, "OEM", StringComparison.OrdinalIgnoreCase)
        || string.Equals(entry.DriverClassification, "OEM", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// History may offer uninstall only after loading or another busy action has finished.
    /// </summary>
    internal static bool ButtonEnabled(bool showingHistory, bool busy) => showingHistory && !busy;

    private static HistoryUninstallDecision Deny(string reason) => new() { Reason = reason };

    private static InstalledWuaUpdate? UniqueTitle(UpdateEntry entry, IReadOnlyList<InstalledWuaUpdate> candidates)
    {
        if (candidates.Count == 0) return null;
        var title = Normalize(entry.Title);
        if (title.Length == 0) return null;
        var matches = candidates.Where(item => Normalize(item.Title) == title).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    private static bool HasKb(InstalledWuaUpdate item, string kb) =>
        item.Kbs.Any(value => string.Equals(NormalizeKb(value), NormalizeKb(kb), StringComparison.OrdinalIgnoreCase));

    private static HashSet<string> KbsOf(UpdateEntry entry)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Collect(entry.KB);
        if (found.Count == 0) Collect(entry.Title);
        return found;

        void Collect(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            foreach (System.Text.RegularExpressions.Match match in
                     System.Text.RegularExpressions.Regex.Matches(text, @"KB\d{5,9}", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                found.Add(match.Value.ToUpperInvariant());
        }
    }

    private static string NormalizeKb(string? kb)
    {
        string value = (kb ?? "").Trim().ToUpperInvariant();
        return value.StartsWith("KB", StringComparison.Ordinal) ? value : (value.Length == 0 ? "" : "KB" + value);
    }

    private static string Normalize(string? title) =>
        System.Text.RegularExpressions.Regex.Replace(title ?? "", @"\s+", " ").Trim().ToUpperInvariant();

    /// <summary>
    /// Maps a WUA uninstall job to History. SucceededWithErrors is not treated as
    /// success unless the selected update's own result is Succeeded with HRESULT 0.
    /// </summary>
    internal static HistoryUninstallOutcome InterpretUninstallResult(
        int jobResultCode,
        int? itemResultCode,
        int itemHResult,
        bool rebootRequired)
    {
        string hex = "0x" + unchecked((uint)itemHResult).ToString("X8");
        if (itemResultCode is null)
            return FailedOutcome(Failed + " Result could not be read.");

        int item = itemResultCode.Value;
        bool itemSucceeded = item == 2 && itemHResult == 0;
        bool jobSucceeded = jobResultCode == 2;
        if (itemSucceeded && (jobSucceeded || jobResultCode == 3))
        {
            return new HistoryUninstallOutcome
            {
                Started = true,
                Succeeded = true,
                RebootRequired = rebootRequired,
                Message = rebootRequired ? SucceededRestart : Succeeded
            };
        }

        if (item == 3 || jobResultCode == 3)
            return FailedOutcome(Partial + " HRESULT=" + hex + ".");

        return FailedOutcome(itemHResult == 0 ? Failed : Failed + " HRESULT=" + hex + ".");
    }

    private static HistoryUninstallOutcome FailedOutcome(string message) => new()
    {
        Started = true,
        Succeeded = false,
        Message = message
    };
}

internal interface IHistoryUninstallRuntime
{
    InstalledWuaRead ReadInstalled();
    HistoryUninstallOutcome Uninstall(string updateId);
}

/// <summary>
/// Asks Windows Update which installed updates can be uninstalled, and starts
/// IUpdateInstaller.Uninstall only for a matching uninstallable identity.
/// </summary>
internal sealed class WuaHistoryUninstallRuntime : IHistoryUninstallRuntime
{
    public InstalledWuaRead ReadInstalled()
    {
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.Session")
                ?? throw new InvalidOperationException("Windows Update Agent is not available.");
            dynamic session = Activator.CreateInstance(type)!;
            dynamic searcher = session.CreateUpdateSearcher();
            var updates = new List<InstalledWuaUpdate>();
            foreach (string criterion in new[] { "IsInstalled=1 and Type='Software'", "IsInstalled=1 and Type='Driver'" })
            {
                dynamic search = searcher.Search(criterion);
                int count = (int)search.Updates.Count;
                for (int i = 0; i < count; i++)
                {
                    try { updates.Add(ReadOne(search.Updates.Item(i))); }
                    catch { /* skip one unreadable installed update */ }
                }
            }
            return InstalledWuaRead.From(updates);
        }
        catch (Exception ex)
        {
            return InstalledWuaRead.Unavailable(ex.Message);
        }
    }

    public HistoryUninstallOutcome Uninstall(string updateId)
    {
        if (string.IsNullOrWhiteSpace(updateId))
            return new HistoryUninstallOutcome { Message = HistoryUninstall.WindowsCannot };

        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.Session")
                ?? throw new InvalidOperationException("Windows Update Agent is not available.");
            dynamic session = Activator.CreateInstance(type)!;
            dynamic searcher = session.CreateUpdateSearcher();
            dynamic? match = null;
            foreach (string criterion in new[] { "IsInstalled=1 and Type='Software'", "IsInstalled=1 and Type='Driver'" })
            {
                dynamic search = searcher.Search(criterion);
                int count = (int)search.Updates.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic candidate = search.Updates.Item(i);
                    string id = "";
                    try { id = Convert.ToString(candidate.Identity.UpdateID) ?? ""; } catch { }
                    if (!id.Equals(updateId, StringComparison.OrdinalIgnoreCase)) continue;
                    match = candidate;
                    break;
                }
                if (match is not null) break;
            }

            if (match is null)
                return new HistoryUninstallOutcome { Message = HistoryUninstall.NotInstalled };
            if (!ReadUninstallable(match))
                return new HistoryUninstallOutcome { Message = HistoryUninstall.WindowsCannot };

            dynamic collection = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
            collection.Add(match);
            dynamic installer = session.CreateUpdateInstaller();
            installer.Updates = collection;
            dynamic result = installer.Uninstall();
            int jobCode = 0;
            bool reboot = false;
            int? itemCode = null;
            int itemHr = 0;
            try { jobCode = (int)result.ResultCode; } catch { }
            try { reboot = (bool)result.RebootRequired; } catch { }
            try
            {
                dynamic item = result.GetUpdateResult(0);
                itemCode = (int)item.ResultCode;
                itemHr = (int)item.HResult;
            }
            catch
            {
                itemCode = null;
            }
            return HistoryUninstall.InterpretUninstallResult(jobCode, itemCode, itemHr, reboot);
        }
        catch (Exception ex)
        {
            return new HistoryUninstallOutcome
            {
                Started = true,
                Succeeded = false,
                Message = HistoryUninstall.Failed + " " + ex.Message
            };
        }
    }

    private static InstalledWuaUpdate ReadOne(dynamic update)
    {
        var kbs = new List<string>();
        try
        {
            foreach (var id in update.KBArticleIDs)
            {
                string kb = Convert.ToString(id) ?? "";
                if (kb.Length == 0) continue;
                kbs.Add(kb.StartsWith("KB", StringComparison.OrdinalIgnoreCase) ? kb.ToUpperInvariant() : "KB" + kb);
            }
        }
        catch (COMException) { }

        string updateId = "";
        try { updateId = Convert.ToString(update.Identity.UpdateID) ?? ""; } catch { }

        return new InstalledWuaUpdate
        {
            UpdateId = updateId,
            Title = Convert.ToString(update.Title) ?? "",
            Kbs = kbs,
            IsUninstallable = ReadUninstallable(update)
        };
    }

    private static bool ReadUninstallable(dynamic update)
    {
        try { return (bool)update.IsUninstallable; }
        catch
        {
            try
            {
                return (bool)update.GetType().InvokeMember(
                    "IsUninstallable",
                    System.Reflection.BindingFlags.GetProperty,
                    null,
                    update,
                    null);
            }
            catch { return false; }
        }
    }
}
