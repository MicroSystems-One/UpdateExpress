namespace UpdateExpress.Services;

/// <summary>Package managers that Update Express can scan for application upgrades.</summary>
public static class ApplicationPackageManagers
{
    public const string WinGet = "WinGet";
    public const string Chocolatey = "Chocolatey";
    public const string Scoop = "Scoop";
    public const string Npm = "npm";

    public static bool IsWinGet(string? manager) =>
        string.IsNullOrWhiteSpace(manager) ||
        string.Equals(manager, WinGet, StringComparison.OrdinalIgnoreCase);

    public static bool IsChocolatey(string? manager) =>
        string.Equals(manager, Chocolatey, StringComparison.OrdinalIgnoreCase);

    /// <summary>Chocolatey reports 3010 and 1641 as successful upgrades that need a restart.</summary>
    internal static bool IsSuccessfulUpgradeExit(string? manager, int exitCode) =>
        exitCode == 0 || (IsChocolatey(manager) && exitCode is 3010 or 1641);

    internal static bool IndicatesRebootRequired(string? manager, int exitCode, string? classificationOutput) =>
        IsWinGet(manager)
            ? WingetReader.IndicatesOsRebootRequired(exitCode, classificationOutput)
            : IsChocolatey(manager) && exitCode is 3010 or 1641;

    /// <summary>Label shown in the Applications grid (WinGet community source stays in <paramref name="wingetChannel"/>).</summary>
    public static string DisplayLabel(string packageManager, string wingetChannel = "")
    {
        if (IsWinGet(packageManager) && !string.IsNullOrWhiteSpace(wingetChannel))
            return WinGet + " (" + wingetChannel.Trim() + ")";
        return string.IsNullOrWhiteSpace(packageManager) ? WinGet : packageManager.Trim();
    }

    internal static int PreferenceRank(string packageManager) => packageManager switch
    {
        _ when IsWinGet(packageManager) => 0,
        _ when string.Equals(packageManager, Chocolatey, StringComparison.OrdinalIgnoreCase) => 1,
        _ when string.Equals(packageManager, Scoop, StringComparison.OrdinalIgnoreCase) => 2,
        _ when string.Equals(packageManager, Npm, StringComparison.OrdinalIgnoreCase) => 3,
        _ => 9
    };
}