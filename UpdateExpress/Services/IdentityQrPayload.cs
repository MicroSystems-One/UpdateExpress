using System.IO;
using System.Text;
using System.Text.Json;

namespace UpdateExpress.Services;

/// <summary>
/// Compact identity QR for the Updates front page. Built without a health check.
/// Time Manager tells this payload apart from the health-report QR by the prefix.
/// </summary>
internal static class IdentityQrPayload
{
    internal const string Prefix = "UEID1:";

    internal sealed record Fields(
        string? DeviceName,
        string? SerialNumber,
        string? Manufacturer,
        string? ProductNumber,
        string? Model,
        string? IpAddress,
        string? OperatingSystem);

    internal static Fields FromLive(
        MachineIdentityReader.Identity identity,
        string? localIp,
        string? operatingSystem) =>
        new(
            identity.DeviceName,
            identity.Serial,
            identity.Manufacturer,
            identity.Product,
            identity.Model,
            localIp,
            operatingSystem);

    internal static string Build(Fields fields)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            WriteOptionalString(writer, "deviceName", Present(fields.DeviceName));
            WriteOptionalString(writer, "serialNumber", RealSerial(fields.SerialNumber, fields.DeviceName));
            WriteOptionalString(writer, "manufacturer", Present(fields.Manufacturer));
            WriteOptionalString(writer, "productNumber", Present(fields.ProductNumber));
            WriteOptionalString(writer, "model", Present(fields.Model));
            WriteOptionalString(writer, "ipAddress", Present(fields.IpAddress));
            string? operatingSystem = Present(fields.OperatingSystem);
            WriteOptionalString(writer, "operatingSystem", operatingSystem);
            if (operatingSystem is not null)
                writer.WriteBoolean("windowsServer", operatingSystem.Contains("Server", StringComparison.OrdinalIgnoreCase));
            writer.WriteEndObject();
        }

        return Prefix + Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Serial for the equipment list. Empty values, display placeholders, OEM filler,
    /// and the Windows device name are omitted. The device name is never used as serial.
    /// </summary>
    internal static string? RealSerial(string? serial, string? deviceName)
    {
        string? text = Present(serial);
        if (text is null || IsPlaceholderSerial(text))
            return null;
        string? name = Present(deviceName);
        if (name is not null && string.Equals(text, name, StringComparison.OrdinalIgnoreCase))
            return null;
        return text;
    }

    internal static bool IsPlaceholderSerial(string? serial)
    {
        string text = (serial ?? "").Trim();
        if (text.Length == 0 || text == "—" || text == "…" || text == "-")
            return true;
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
            return true;
        return false;
    }

    private static void WriteOptionalString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is string text)
            writer.WriteString(name, text);
    }

    private static string? Present(string? value)
    {
        string text = (value ?? "").Trim();
        if (text.Length == 0 || text == "—" || text == "…")
            return null;
        return text;
    }
}
