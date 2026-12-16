namespace UpdateExpress.Services.UpdateHealth;

internal sealed class UninstallSafetyResult
{
    public bool Allowed { get; init; }
    public string Reason { get; init; } = "";
    public bool WarnsAboutSecurityFixes { get; init; }
}

/// <summary>
/// Decides whether removal may be offered. It never starts removal.
/// Unattended removal is always refused.
/// </summary>
internal static class UpdateUninstallSafetyValidator
{
    internal static UninstallSafetyResult Evaluate(
        UpdateAdvisory advisory,
        LocalUpdateInventory inventory,
        bool administratorConfirmed,
        bool unattended)
    {
        if (unattended)
            return Deny("Update removal is never started unattended.");
        if (!administratorConfirmed)
            return Deny("An administrator has not confirmed removal.");
        if (advisory.ContainsUntrustedCommands)
            return Deny("The advisory text contains commands. Removal is not started from that text.");
        if (advisory.Removal != RemovalSupport.Supported || advisory.DocumentedRemediation != RemediationKind.UninstallUpdate)
            return Deny("Microsoft has not documented removal for this package.");
        if (!string.IsNullOrWhiteSpace(advisory.ResolvingKb))
            return Deny("A resolving update is documented. Install that update instead of removing the current one.");

        string kb = UpdateAdvisoryMatcher.NormalizeKb(advisory.AffectedKbs.FirstOrDefault());
        var package = inventory.Packages.FirstOrDefault(item =>
            UpdateAdvisoryMatcher.NormalizeKb(item.Kb) == kb && kb.Length > 0);
        if (package is null || !package.Active || package.Superseded)
            return Deny("The update is not an active installed package.");
        if (!package.Removable)
            return Deny("Servicing metadata says this package cannot be removed.");
        if (inventory.SupersededKbs.Any(item => UpdateAdvisoryMatcher.NormalizeKb(item) == kb))
            return Deny("A newer update already supersedes this package.");
        if (inventory.PendingRestart)
            return Deny("Windows is waiting to restart. Removal is not offered until the restart state is checked again.");

        return new UninstallSafetyResult
        {
            Allowed = true,
            WarnsAboutSecurityFixes = true,
            Reason = "Removing a cumulative security update can remove unrelated security fixes from the same package."
        };
    }

    private static UninstallSafetyResult Deny(string reason) => new() { Allowed = false, Reason = reason };
}
