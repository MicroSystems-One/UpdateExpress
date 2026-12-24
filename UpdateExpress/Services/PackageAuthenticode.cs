using System;
using System.Collections.Generic;

namespace UpdateExpress.Services;

/// <summary>
/// Authenticode policy for downloaded packages. An unsigned file is allowed where the
/// current channel is still unsigned. A signature that is present must be valid and
/// from an expected publisher.
/// </summary>
internal static class PackageAuthenticode
{
    internal static readonly string[] SelfUpdatePublishers = ["MicroSystems"];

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
        var publishers = new List<string>
        {
            "Microsoft",
            "Microsoft Corporation",
            "Microsoft Windows Hardware Compatibility Publisher"
        };
        string key = (brand ?? "") + " " + (url ?? "");
        if (Contains(key, "lenovo"))
            publishers.Add("Lenovo");
        if (Contains(key, "dell"))
            publishers.Add("Dell");
        if (Contains(key, "hewlett") || Contains(key, "hp.com") || Contains(key, "hp ") ||
            string.Equals((brand ?? "").Trim(), "HP", StringComparison.OrdinalIgnoreCase))
        {
            publishers.Add("HP Inc");
            publishers.Add("Hewlett-Packard");
            publishers.Add("Hewlett Packard");
            publishers.Add("HP Development");
        }
        return publishers;
    }

    internal static bool PublisherMatches(AuthenticodeSignature signature, IReadOnlyList<string> expectedPublishers)
    {
        foreach (var expected in expectedPublishers)
        {
            if (string.IsNullOrWhiteSpace(expected)) continue;
            if (Contains(signature.SignerOrganization, expected) || Contains(signature.SignerName, expected))
                return true;
        }
        return false;
    }

    private static bool Contains(string? value, string token) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Contains(token, StringComparison.OrdinalIgnoreCase);
}
