using Microsoft.Win32;

namespace UpdateExpress.Services.UpdateHealth;

/// <summary>
/// Reads the current Windows build and the Component Based Servicing package state.
/// History rows are not treated as proof that a package is still installed.
/// </summary>
internal static class InstalledUpdateInventoryService
{
    internal static LocalUpdateInventory Read(IReadOnlyList<string>? availableKbs = null, IReadOnlyList<string>? hardwareTokens = null)
    {
        var packages = new List<InstalledPackage>();
        bool complete = true;
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages");
            if (root is null) complete = false;
            else
            {
                foreach (var name in root.GetSubKeyNames())
                {
                    string kb = UpdateAdvisoryMatcher.NormalizeKb(name);
                    if (kb.Length == 0) continue;
                    using var package = root.OpenSubKey(name);
                    int state = package?.GetValue("CurrentState") is int current ? current : -1;
                    bool active = state == 0x70;
                    bool superseded = state == 0x50;
                    if (!active && !superseded) continue;
                    packages.Add(new InstalledPackage
                    {
                        Kb = kb,
                        Status = active ? "Installed" : "Superseded",
                        Active = active,
                        Superseded = superseded,
                        Removable = active && name.Contains("Package_for_RollupFix", StringComparison.OrdinalIgnoreCase)
                    });
                }
            }
        }
        catch
        {
            complete = false;
        }

        string product = "";
        string edition = "";
        string display = "";
        string build = "";
        string ubr = "";
        try
        {
            using var current = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            product = current?.GetValue("ProductName") as string ?? "";
            edition = current?.GetValue("EditionID") as string ?? "";
            display = current?.GetValue("DisplayVersion") as string ?? "";
            build = current?.GetValue("CurrentBuild") as string ?? "";
            if (current?.GetValue("UBR") is int revision) ubr = revision.ToString();
        }
        catch
        {
            complete = false;
        }

        bool reboot = false;
        try
        {
            using var rebootKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            reboot = rebootKey is not null;
        }
        catch { /* pending restart stays unknown and uninstall stays closed */ }

        return new LocalUpdateInventory
        {
            ProductName = product,
            Edition = edition,
            DisplayVersion = display,
            Build = build,
            Ubr = ubr,
            Architecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
            PendingRestart = reboot,
            InventoryComplete = complete && build.Length > 0,
            Packages = packages,
            AvailableKbs = (availableKbs ?? Array.Empty<string>()).Select(UpdateAdvisoryMatcher.NormalizeKb).Where(kb => kb.Length > 0).Distinct().ToList(),
            HardwareTokens = hardwareTokens ?? Array.Empty<string>(),
            SupersededKbs = packages.Where(item => item.Superseded).Select(item => item.Kb).Distinct().ToList()
        };
    }
}
