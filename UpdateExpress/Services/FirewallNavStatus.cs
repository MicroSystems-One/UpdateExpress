using System.Collections.Generic;

namespace UpdateExpress.Services;

/// <summary>
/// One filled brick-wall firewall icon for the left-menu status block.
/// Red when any of Private, Public, or Domain is off; green only when all three are on.
/// </summary>
internal static class FirewallNavStatus
{
    internal const string OnHex = "#107C41";
    internal const string OffHex = "#C42B1C";
    internal const string UnknownHex = "#8A8A8A";

    internal static string ColorHex(IReadOnlyDictionary<string, bool?> profiles)
    {
        bool? privateOn = Read(profiles, "Private");
        bool? publicOn = Read(profiles, "Public");
        bool? domainOn = Read(profiles, "Domain");
        if (privateOn == false || publicOn == false || domainOn == false)
            return OffHex;
        if (privateOn == true && publicOn == true && domainOn == true)
            return OnHex;
        return UnknownHex;
    }

    internal static bool? Read(IReadOnlyDictionary<string, bool?> profiles, string name) =>
        profiles.TryGetValue(name, out var value) ? value : null;
}
