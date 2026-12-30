namespace UpdateExpress.Services.Debloat;

internal sealed class DebloatInstalledApp
{
    public string Name { get; init; } = "";
    public string Publisher { get; init; } = "";
    public string PackageFullName { get; init; } = "";
    public string PackageFamilyName { get; init; } = "";
    public bool IsFramework { get; init; }
    public bool NonRemovable { get; init; }
    public string SignatureKind { get; init; } = "";
}

internal sealed class DebloatOffer
{
    public required DebloatInstalledApp App { get; init; }
    public required string ReasonEnglish { get; init; }
}

internal sealed class DebloatRemovalResult
{
    public required string PackageFullName { get; init; }
    public required string Name { get; init; }
    public bool Succeeded { get; init; }
    public string Detail { get; init; } = "";
}

internal interface IDebloatRemover
{
    Task<DebloatRemovalResult> RemoveAsync(DebloatInstalledApp app, CancellationToken cancellationToken);
}
