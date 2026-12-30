namespace UpdateExpress.Services.Debloat;

/// <summary>
/// Plans and runs Debloat removals. An empty selection removes nothing and never
/// calls the remover. Protected packages are dropped even if they were selected.
/// </summary>
internal static class DebloatRemoval
{
    internal static IReadOnlyList<DebloatInstalledApp> PackagesToRemove(
        IReadOnlyList<DebloatOffer> offered,
        IReadOnlyCollection<string>? selectedPackageFullNames)
    {
        if (selectedPackageFullNames is null || selectedPackageFullNames.Count == 0)
            return Array.Empty<DebloatInstalledApp>();

        var selected = new HashSet<string>(selectedPackageFullNames, StringComparer.OrdinalIgnoreCase);
        var planned = new List<DebloatInstalledApp>();
        foreach (var offer in offered)
        {
            if (!selected.Contains(offer.App.PackageFullName)) continue;
            if (!DebloatPolicy.IsOffered(offer.App)) continue;
            planned.Add(offer.App);
        }
        return planned;
    }

    internal static async Task<IReadOnlyList<DebloatRemovalResult>> ExecuteAsync(
        IReadOnlyList<DebloatOffer> offered,
        IReadOnlyCollection<string>? selectedPackageFullNames,
        IDebloatRemover remover,
        CancellationToken cancellationToken)
    {
        var planned = PackagesToRemove(offered, selectedPackageFullNames);
        if (planned.Count == 0)
            return Array.Empty<DebloatRemovalResult>();

        var results = new List<DebloatRemovalResult>(planned.Count);
        foreach (var app in planned)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!DebloatPolicy.IsOffered(app))
            {
                results.Add(new DebloatRemovalResult
                {
                    PackageFullName = app.PackageFullName,
                    Name = app.Name,
                    Succeeded = false,
                    Detail = "Protected package was not removed."
                });
                continue;
            }
            results.Add(await remover.RemoveAsync(app, cancellationToken).ConfigureAwait(false));
        }
        return results;
    }
}
