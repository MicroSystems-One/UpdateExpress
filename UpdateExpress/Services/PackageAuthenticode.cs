using System;
using System.Collections.Generic;
using System.Linq;

namespace UpdateExpress.Services;

/// <summary>
/// Authenticode policy for downloaded packages. An unsigned file is allowed where the
/// current channel is still unsigned. A signature that is present must be valid and
/// from an expected publisher identity.
/// </summary>
internal static class PackageAuthenticode
{
    internal static readonly string[] SelfUpdatePublishers = ["MicroSystems"];

    private static readonly string[] MicrosoftPublishers =
    [
        "Microsoft Corporation",
        "Microsoft Windows",
        "Microsoft Windows Hardware Compatibility Publisher"
    ];

    private static readonly string[] LenovoPublishers =
    [
        "Lenovo",
        "Lenovo Group Ltd.",
        "Lenovo Group Ltd",
        "Lenovo (United States) Inc.",
        "Lenovo (United States) Inc",
        "Lenovo PC HK Limited"
    ];

    private static readonly string[] DellPublishers =
    [
        "Dell Inc.",
        "Dell Inc",
        "Dell Technologies Inc.",
        "Dell Technologies Inc",
        "Dell Technologies",
        "Dell Products L.P.",
        "Dell Products LP"
    ];

    private static readonly string[] HpPublishers =
    [
        "HP Inc.",
        "HP Inc",
        "Hewlett-Packard Company",
        "Hewlett-Packard",
        "Hewlett Packard Company",
        "Hewlett Packard",
        "HP Development Company, L.P.",
        "HP Development Company LP"
    ];

    internal readonly record struct Decision(bool Accepted, bool Unsigned, string Detail);

    internal static Decision Evaluate(string path, IReadOnlyList<string> expectedPublishers, bool allowUnsigned)
        => Evaluate(AuthenticodeSignature.Read(path), expectedPublishers, allowUnsigned);

    internal static Decision Evaluate(AuthenticodeSignature signature, IReadOnlyList<string> expectedPublishers, bool allowUnsigned)
    {
        if (!signature.SignaturePresent)
        {
            return allowUnsigned
                ? new(true, true, "unsigned")
                : new(false, true, "unsigned");
        }

        if (!signature.Trusted)
            return new(false, false, "The file has an Authenticode signature that Windows does not trust. " + signature.Describe());

        if (!PublisherMatches(signature, expectedPublishers))
            return new(false, false, "The file is signed, but not by the expected publisher. " + signature.Describe());

        return new(true, false, signature.Describe());
    }

    internal static IReadOnlyList<string> OemPublishers(string? brand, string? url)
    {
        var publishers = new List<string>(MicrosoftPublishers);
        string key = ((brand ?? "") + " " + (url ?? "")).ToLowerInvariant();
        if (key.Contains("lenovo", StringComparison.Ordinal))
            publishers.AddRange(LenovoPublishers);
        if (key.Contains("dell", StringComparison.Ordinal))
            publishers.AddRange(DellPublishers);
        if (key.Contains("hewlett", StringComparison.Ordinal) ||
            key.Contains("hp.com", StringComparison.Ordinal) ||
            string.Equals((brand ?? "").Trim(), "HP", StringComparison.OrdinalIgnoreCase))
            publishers.AddRange(HpPublishers);
        return publishers;
    }

    internal static bool PublisherMatches(AuthenticodeSignature signature, IReadOnlyList<string> expectedPublishers)
    {
        string organization = Normalize(signature.SignerOrganization);
        string name = Normalize(signature.SignerName);
        foreach (var expected in expectedPublishers)
        {
            string identity = Normalize(expected);
            if (identity.Length == 0) continue;
            if (organization == identity || name == identity)
                return true;
        }
        return false;
    }

    internal static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var parts = value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', parts).ToLowerInvariant();
    }
}
