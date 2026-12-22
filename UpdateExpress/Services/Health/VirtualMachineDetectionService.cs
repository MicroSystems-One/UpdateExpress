using Microsoft.Win32;

namespace UpdateExpress.Services.Health;

internal sealed record VirtualMachineInfo(
    bool? IsVirtual,
    string Platform,
    string Evidence,
    string DataSource);

/// <summary>
/// Identifies common hypervisors from firmware and hardware identity strings.
/// A failed read is unknown, never treated as physical hardware.
/// </summary>
internal static class VirtualMachineDetectionService
{
    internal static VirtualMachineInfo Detect(
        string? manufacturer = null,
        string? model = null,
        string? bios = null)
    {
        string combined = string.Join(" ", manufacturer, model, bios).Trim();
        if (combined.Length == 0)
        {
            try
            {
                var live = ReadRegistry();
                manufacturer = live.Manufacturer;
                model = live.Model;
                bios = live.Bios;
                combined = string.Join(" ", manufacturer, model, bios).Trim();
            }
            catch (Exception ex)
            {
                return new(null, "", ex.Message, @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");
            }
        }

        return Classify(combined);
    }

    internal static VirtualMachineInfo Classify(string combined)
    {
        if (string.IsNullOrWhiteSpace(combined))
            return new(null, "", "Identity strings were empty.", @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");

        if (Contains(combined, "VMware"))
            return new(true, "VMware", combined, @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");
        if (Contains(combined, "VirtualBox") || Contains(combined, "innotek"))
            return new(true, "VirtualBox", combined, @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");
        if (Contains(combined, "QEMU") || Contains(combined, "KVM") || Contains(combined, "Bochs"))
            return new(true, "QEMU/KVM", combined, @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");
        if (Contains(combined, "Hyper-V") || (Contains(combined, "Virtual Machine") && Contains(combined, "Microsoft")))
            return new(true, "Hyper-V", combined, @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");
        if (Contains(combined, "Xen") || Contains(combined, "HVM domU"))
            return new(true, "Xen", combined, @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");
        if (Contains(combined, "Parallels"))
            return new(true, "Parallels", combined, @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");
        if (Contains(combined, "Virtual Machine") || Contains(combined, "Virtual Platform"))
            return new(true, "Virtual machine", combined, @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");

        return new(false, "", combined, @"HKLM\HARDWARE\DESCRIPTION\System\BIOS");
    }

    private static (string Manufacturer, string Model, string Bios) ReadRegistry()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        if (key is null) return ("", "", "");
        return (
            key.GetValue("SystemManufacturer")?.ToString() ?? "",
            key.GetValue("SystemProductName")?.ToString() ?? "",
            string.Join(" ", key.GetValue("BIOSVendor")?.ToString(), key.GetValue("BIOSVersion")?.ToString()));
    }

    private static bool Contains(string haystack, string needle) =>
        haystack.Contains(needle, StringComparison.OrdinalIgnoreCase);
}
