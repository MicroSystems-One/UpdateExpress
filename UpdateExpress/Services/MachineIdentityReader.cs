using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace UpdateExpress.Services;

/// <summary>
/// SMBIOS identity for the PC running Update Express.
/// Shown in the window only. Do not write these values into logs or diagnostics.
/// </summary>
internal static class MachineIdentityReader
{
    internal sealed record Identity(string Manufacturer, string Model, string Product, string Serial, string DeviceName);

    internal static Identity ReadFast()
    {
        var registry = ReadRegistry();
        return Present(registry.Manufacturer, registry.Model, registry.Product, registry.Serial);
    }

    /// <summary>
    /// Identity for the health check and its UEHR1 QR. Same firmware read as the overview
    /// after the CIM query finishes. ReadFast leaves the serial empty and, on Lenovo,
    /// can swap the marketing model with the machine-type product number.
    /// </summary>
    internal static Identity ReadForHealthCheck() => Read();

    internal static Identity Read()
    {
        var registry = ReadRegistry();
        var firmware = ReadFirmware();
        string manufacturer = First(firmware.Manufacturer, registry.Manufacturer);
        string model = First(firmware.Model, registry.Model);
        string product = First(firmware.Product, registry.Product);
        string serial = ChooseSerial(
            First(firmware.Serial, registry.Serial),
            firmware.Uuid,
            DetectedVirtualMachine(manufacturer, model));
        return Present(manufacturer, model, product, serial);
    }

    /// <summary>
    /// Keep a real firmware serial. On a detected virtual machine with no serial,
    /// use the SMBIOS UUID. A physical PC with no serial stays empty. The Windows
    /// device name and a generated random value are never used.
    /// </summary>
    internal static string ChooseSerial(string? serial, string? uuid, bool isVirtual)
    {
        string cleaned = Clean(serial);
        if (cleaned.Length > 0 && !IdentityQrPayload.IsPlaceholderSerial(cleaned))
            return cleaned;
        if (!isVirtual)
            return "";
        return StableVmUuid(uuid);
    }

    /// <summary>
    /// SMBIOS UUID in lowercase hyphenated form. Empty, all-zero, and all-F values
    /// are rejected. The same UUID always yields the same string.
    /// </summary>
    internal static string StableVmUuid(string? uuid)
    {
        string text = (uuid ?? "").Trim();
        if (text.StartsWith('{') && text.EndsWith('}') && text.Length > 2)
            text = text[1..^1].Trim();
        if (!Guid.TryParse(text, out var guid) || guid == Guid.Empty)
            return "";
        if (text.Replace("-", "").All(c => c is 'F' or 'f'))
            return "";
        return guid.ToString("D");
    }

    /// <summary>
    /// True only when firmware or BIOS strings name a hypervisor. A failed or empty
    /// read is not treated as a virtual machine, so a physical PC cannot pick up the fallback.
    /// </summary>
    internal static bool DetectedVirtualMachine(string? manufacturer, string? model)
    {
        var named = Health.VirtualMachineDetectionService.Detect(manufacturer, model, ReadBiosHint());
        if (named.IsVirtual == true)
            return true;
        var registry = Health.VirtualMachineDetectionService.Detect();
        return registry.IsVirtual == true;
    }

    private static Identity Present(string manufacturer, string model, string product, string serial) =>
        new(Show(TitleCaseManufacturer(manufacturer)), Show(model), Show(product), Show(serial), Show(Environment.MachineName));

    private static string Show(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    /// <summary>LENOVO → Lenovo; leave short acronyms (HP, IBM) alone.</summary>
    private static string TitleCaseManufacturer(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        if (text.Length <= 3) return text;
        if (text.Any(char.IsLower)) return text;
        return char.ToUpperInvariant(text[0]) + text[1..].ToLowerInvariant();
    }

    private readonly record struct Raw(string Manufacturer, string Model, string Product, string Serial, string Uuid = "");

    private static Raw ReadRegistry()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (key is null) return default;
            string manufacturer = Clean(key.GetValue("SystemManufacturer") as string);
            string model = Clean(key.GetValue("SystemProductName") as string);
            string product = Clean(key.GetValue("SystemSKU") as string);
            return new(manufacturer, model, product, "");
        }
        catch { return default; }
    }

    private static Raw ReadFirmware()
    {
        const string script = """
            $ErrorActionPreference='Stop'
            $cs = Get-CimInstance -ClassName Win32_ComputerSystem
            $bios = Get-CimInstance -ClassName Win32_BIOS
            $prod = Get-CimInstance -ClassName Win32_ComputerSystemProduct
            [pscustomobject]@{
              Manufacturer = [string]$cs.Manufacturer
              Model = [string]$cs.Model
              Sku = [string]$prod.SKUNumber
              ProductName = [string]$prod.Name
              ProductVersion = [string]$prod.Version
              Serial = [string]$bios.SerialNumber
              IdentifyingNumber = [string]$prod.IdentifyingNumber
              Uuid = [string]$prod.UUID
            } | ConvertTo-Json -Compress
            """;
        try
        {
            var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -NonInteractive -EncodedCommand " + encoded,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = false,
                    StandardOutputEncoding = System.Text.Encoding.UTF8
                }
            };
            process.Start();
            var outputTask = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(12000))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return default;
            }
            string output = outputTask.GetAwaiter().GetResult();
            if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(output)) return default;
            using var json = JsonDocument.Parse(output);
            var root = json.RootElement;
            string manufacturer = Clean(JsonText(root, "Manufacturer"));
            string model = Clean(JsonText(root, "Model"));
            string sku = Clean(JsonText(root, "Sku"));
            string productName = Clean(JsonText(root, "ProductName"));
            string productVersion = Clean(JsonText(root, "ProductVersion"));
            string serial = Clean(JsonText(root, "Serial"));
            string identifying = Clean(JsonText(root, "IdentifyingNumber"));
            string uuid = Clean(JsonText(root, "Uuid"));
            if (IsGuid(productName)) productName = "";
            if (IsGuid(identifying)) identifying = "";
            // SKU is the product number HP and Dell support pages ask for.
            // Lenovo often leaves SKU empty and puts the MTM in Win32_ComputerSystem.Model
            // (e.g. 10YM0027MX). The marketing model (e.g. ThinkCentre M630e) may be in
            // Win32_ComputerSystemProduct.Name OR .Version — #90 only checked Name, so
            // Version-only Lenovos kept Model=MTM and let Code(Version) park the marketing
            // name in Produktnr (M630e has digits, so Code treated it as a product code).
            var (resolvedModel, resolvedProduct) = ResolveModelAndProduct(model, sku, productName, productVersion);
            return new(manufacturer, resolvedModel, resolvedProduct, First(serial, identifying), uuid);
        }
        catch { return default; }
    }

    /// <summary>
    /// Map CIM fields to UI Model (marketing) + Product (MTM/SKU).
    /// </summary>
    private static (string Model, string Product) ResolveModelAndProduct(
        string model,
        string sku,
        string productName,
        string productVersion)
    {
        string marketing = FirstMarketing(productName, productVersion);
        if (LooksLikeMachineType(model) && !string.IsNullOrEmpty(marketing))
            return (marketing, First(MachineTypeOrEmpty(sku), model));

        // Inverted: Model already marketing, Name holds MTM.
        if (LooksLikeMarketingModel(model) && LooksLikeMachineType(productName))
            return (model, First(MachineTypeOrEmpty(sku), productName));

        // HP/Dell/etc.: SKU first; never treat a marketing Version (…M630e) as Produktnr.
        string product = First(
            sku,
            MachineTypeOrEmpty(productName),
            Different(productName, model),
            MachineTypeOrEmpty(productVersion));
        return (model, product);
    }

    private static string JsonText(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static string First(params string[] values)
    {
        foreach (var value in values)
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
        return "";
    }

    private static string Different(string value, string other) =>
        string.IsNullOrWhiteSpace(value) || string.Equals(value.Trim(), other.Trim(), StringComparison.OrdinalIgnoreCase)
            ? ""
            : value;

    private static string FirstMarketing(params string[] values)
    {
        foreach (var value in values)
            if (LooksLikeMarketingModel(value)) return value.Trim();
        return "";
    }

    private static string MachineTypeOrEmpty(string value) =>
        LooksLikeMachineType(value) ? value.Trim() : "";

    private static string ReadBiosHint()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (key is null) return "";
            return string.Join(" ",
                key.GetValue("BIOSVendor") as string,
                key.GetValue("BIOSVersion") as string,
                key.GetValue("SystemManufacturer") as string,
                key.GetValue("SystemProductName") as string);
        }
        catch { return ""; }
    }

    private static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var text = value.Trim();
        if (text.Equals("None", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("Default string", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("To Be Filled By O.E.M.", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("System Serial Number", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("System Manufacturer", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("System Product Name", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("Not Specified", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("Not Available", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("O.E.M.", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("Chassis Serial Number", StringComparison.OrdinalIgnoreCase) ||
            text.All(c => c == '0'))
            return "";
        return text;
    }

    private static bool IsGuid(string value) => Guid.TryParse(value, out _);

    /// <summary>Lenovo MTM / product codes: e.g. 10YM0027MX — digits, no spaces.</summary>
    internal static bool LooksLikeMachineType(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim();
        if (text.Contains(' ') || text.Length is < 5 or > 20) return false;
        return text.Any(char.IsDigit) && text.All(c => char.IsLetterOrDigit(c) || c is '-' or '_');
    }

    /// <summary>Marketing model names: e.g. ThinkCentre M630e / M720q.</summary>
    internal static bool LooksLikeMarketingModel(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim();
        if (LooksLikeMachineType(text)) return false;
        return text.Any(char.IsLetter) && (text.Contains(' ') || text.Any(char.IsLower));
    }
}
