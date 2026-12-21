using System;
using System.Text.RegularExpressions;

namespace UpdateExpress.Services;

/// <summary>
/// Turns a recorded maintenance failure into wording a normal Windows user can read.
/// Does not change the stored ledger, install, or restart path.
/// </summary>
internal static class MaintenanceFailureCopy
{
    private static readonly Regex GuidPattern = new(
        @"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b",
        RegexOptions.Compiled);
    private static readonly Regex HResultPattern = new(
        @"\b0x[0-9A-Fa-f]{8}\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex LeadingKb = new(
        @"^KB\d+\s*[—–-]\s*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex TrailingKb = new(
        @"\s*[—–-]\s*KB\d+\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex VersionSuffix = new(
        @"\s*\((?:versjon|version)\s+[^)]+\)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ChannelSuffix = new(
        @"\s*[—–-]\s*(?:Gjeldende kanal|Current Channel).*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex IdentityToken = new(
        @"\bID\s*=\s*\S+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    internal static string FriendlyName(string? title)
    {
        string name = (title ?? "").Trim();
        if (name.Length == 0) return "";

        name = ChannelSuffix.Replace(name, "");
        name = VersionSuffix.Replace(name, "");
        name = IdentityToken.Replace(name, "");
        name = GuidPattern.Replace(name, "");
        name = HResultPattern.Replace(name, "");

        var leading = LeadingKb.Match(name);
        if (leading.Success)
        {
            string rest = name[leading.Length..].Trim();
            if (rest.Length > 0) name = rest;
        }

        name = TrailingKb.Replace(name, "");
        name = Regex.Replace(name, @"\s{2,}", " ").Trim(' ', '-', '–', '—', ':');
        return name;
    }

    /// <summary>
    /// A plain-language reason when one can be taken from the recorded detail.
    /// Technical leftovers are dropped so the caller can say no further explanation is available.
    /// </summary>
    internal static string? SimpleReason(string? detail, Func<string, string> t)
    {
        string text = (detail ?? "").Trim();
        if (text.Length == 0
            || string.Equals(text, "Failed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "Mislykket", StringComparison.OrdinalIgnoreCase))
            return null;

        if (ContainsAny(text,
                "not returned by current WUA search",
                "possibly superseded or already installed",
                "Ingen valgte oppdateringer kan installeres",
                "valgte ID-er ble funnet"))
            return t("It may already be installed, or a newer update may have replaced it.");

        // All-users upgrade failures mention that the app is already installed for everyone.
        // That is not the recorded outcome; keep the actual upgrade failure.
        if (IsAllUsersUpgradeFailure(text))
            return AllUsersUpgradeFailureReason(text, t);

        if (IsAlreadyInstalledOutcome(text))
            return t("It is already installed.");

        if (ContainsWord(text, "hidden") || ContainsAny(text, "skjult"))
            return t("This update is hidden on this PC.");

        if (ContainsAny(text, "requires interactive input", "interactive input", "interaktiv"))
            return t("This update needs someone to finish a prompt on this PC.");

        if (ContainsAny(text, "Update Health Protection deferred", "Update Health Protection postponed"))
            return t("This update was postponed because of a known issue.");

        if (ContainsAny(text, "Compatibility rejected", "Kompatibilitet avvist"))
            return t("This update was not compatible with this PC.");

        var code = HResultPattern.Match(text);
        if (code.Success)
        {
            var info = WindowsUpdateErrorCatalog.Lookup(code.Value);
            if (info.IsKnown && !string.IsNullOrWhiteSpace(info.Summary) && !LooksTechnical(info.Summary))
                return t(info.Summary);
            return null;
        }

        if (LooksTechnical(text))
            return null;

        return text;
    }

    internal static bool LooksTechnical(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (GuidPattern.IsMatch(text) || HResultPattern.IsMatch(text) || IdentityToken.IsMatch(text))
            return true;
        return ContainsAny(text,
            "WUA",
            "HRESULT",
            "ResultCode",
            "UpdateID",
            "Gjeldende kanal",
            "Current Channel",
            "0x");
    }

    private static bool IsAllUsersUpgradeFailure(string text) =>
        ContainsAny(text,
            "Failed (all users)",
            "Feilet (alle brukere)",
            "already installed for all users",
            "already installed for everyone",
            "allerede installert for alle brukere");

    private static string AllUsersUpgradeFailureReason(string text, Func<string, string> t)
    {
        if (ContainsAny(text,
                "needs administrator approval",
                "Approve administrator",
                "Godta administrator",
                "krever administrator",
                "lacked ALLUSERS",
                "manglet ALLUSERS"))
            return t("The upgrade failed because this app is installed for all users and needs administrator approval.");

        return t("The upgrade failed because this app is installed for all users. Close the app if it is running, or try again after a restart.");
    }

    /// <summary>
    /// True only when the recorded outcome itself is that the update is already installed.
    /// A failure reason that merely mentions those words is not this outcome.
    /// </summary>
    private static bool IsAlreadyInstalledOutcome(string text)
    {
        string outcome = text.Trim().TrimEnd('.');
        if (outcome.Equals("already installed", StringComparison.OrdinalIgnoreCase)
            || outcome.Equals("allerede installert", StringComparison.OrdinalIgnoreCase))
            return true;

        return Regex.IsMatch(
            outcome,
            @"(?:^|:)\s*(?:already installed|allerede installert)$",
            RegexOptions.IgnoreCase);
    }

    private static bool ContainsAny(string text, params string[] parts)
    {
        foreach (string part in parts)
        {
            if (text.Contains(part, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool ContainsWord(string text, string word) =>
        Regex.IsMatch(text, @"\b" + Regex.Escape(word) + @"\b", RegexOptions.IgnoreCase);
}
