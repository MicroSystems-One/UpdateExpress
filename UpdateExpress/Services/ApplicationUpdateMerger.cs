namespace UpdateExpress.Services;

/// <summary>Merges application upgrades from several package managers without duplicate rows.</summary>
public static class ApplicationUpdateMerger
{
    /// <summary>Prefer WinGet when the same app appears from multiple managers.</summary>
    public static List<AppUpdate> MergeWithoutDuplicates(IEnumerable<AppUpdate> updates)
    {
        var list = updates?.ToList() ?? new List<AppUpdate>();
        var kept = new List<AppUpdate>();
        foreach (var app in list.OrderBy(a => ApplicationPackageManagers.PreferenceRank(a.PackageManager)))
        {
            if (IsDuplicate(app, kept))
                continue;
            kept.Add(app);
        }
        return kept;
    }

    internal static bool IsDuplicate(AppUpdate candidate, IReadOnlyList<AppUpdate> existing)
    {
        string candidateId = NormalizeId(candidate.Id);
        string candidateName = NormalizeName(candidate.Name);
        foreach (var other in existing)
        {
            if (string.Equals(NormalizeId(other.Id), candidateId, StringComparison.Ordinal) && candidateId.Length > 0)
                return true;
            if (NamesLikelySame(candidate, other))
                return true;
            if (candidateName.Length > 0 && candidateName == NormalizeName(other.Name))
                return true;
        }
        return false;
    }

    private static bool NamesLikelySame(AppUpdate a, AppUpdate b)
    {
        string na = NormalizeName(a.Name);
        string nb = NormalizeName(b.Name);
        if (na.Length == 0 || nb.Length == 0) return false;
        if (na == nb) return true;
        if (na.Contains(nb, StringComparison.Ordinal) || nb.Contains(na, StringComparison.Ordinal))
            return Math.Min(na.Length, nb.Length) >= 4;
        return false;
    }

    internal static string NormalizeName(string name)
    {
        var chars = name.Trim().ToLowerInvariant().Where(c => char.IsLetterOrDigit(c)).ToArray();
        return new string(chars);
    }

    internal static string NormalizeId(string id) => id.Trim().ToLowerInvariant();
}