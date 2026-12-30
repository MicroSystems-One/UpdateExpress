namespace UpdateExpress.Services;

/// <summary>Installs one application upgrade using the package manager that reported it.</summary>
public static class ApplicationPackageUpgrader
{
    public static async Task<ApplicationUpgradeOutcome> UpgradeAsync(
        AppUpdate app,
        CancellationToken cancellationToken,
        Action? beforeElevatedWingetRetry = null)
    {
        if (app is null) throw new ArgumentNullException(nameof(app));
        string manager = app.PackageManager;

        if (ApplicationPackageManagers.IsWinGet(manager))
        {
            var upgraded = await WingetReader.UpgradeWithAllUsersRetryAsync(
                app.Id,
                cancellationToken,
                beforeElevatedRetry: beforeElevatedWingetRetry,
                listedSource: app.Source).ConfigureAwait(false);
            return new ApplicationUpgradeOutcome(
                upgraded.ExitCode,
                upgraded.Output,
                upgraded.AdminAttempted,
                upgraded.OutputForClassification,
                ApplicationPackageManagers.WinGet);
        }

        if (string.Equals(manager, ApplicationPackageManagers.Chocolatey, StringComparison.OrdinalIgnoreCase))
        {
            var (code, output) = await ChocolateyReader.UpgradeAsync(app.Id, cancellationToken).ConfigureAwait(false);
            return new ApplicationUpgradeOutcome(code, output, false, output, ApplicationPackageManagers.Chocolatey);
        }

        if (string.Equals(manager, ApplicationPackageManagers.Scoop, StringComparison.OrdinalIgnoreCase))
        {
            var (code, output) = await ScoopReader.UpgradeAsync(app.Id, cancellationToken).ConfigureAwait(false);
            return new ApplicationUpgradeOutcome(code, output, false, output, ApplicationPackageManagers.Scoop);
        }

        if (string.Equals(manager, ApplicationPackageManagers.Npm, StringComparison.OrdinalIgnoreCase))
        {
            var (code, output) = await NpmReader.UpgradeAsync(app.Id, cancellationToken).ConfigureAwait(false);
            return new ApplicationUpgradeOutcome(code, output, false, output, ApplicationPackageManagers.Npm);
        }

        throw new InvalidOperationException("Unsupported package manager: " + manager);
    }
}

public readonly record struct ApplicationUpgradeOutcome(
    int ExitCode,
    string Output,
    bool AdminAttempted,
    string ClassificationOutput,
    string PackageManager);