using System.Text.RegularExpressions;

namespace UpdateExpress.Services.UpdateHealth;

/// <summary>
/// Classifies documented issue text into a local risk. The result is marked as a local inference
/// and is not presented as a Microsoft severity score.
/// </summary>
internal static class UpdateRiskEvaluator
{
    private static readonly (string Category, LocalRisk Risk, Regex Pattern)[] Rules =
    {
        ("Windows startup failure", LocalRisk.Severe, new(@"\b(startup failure|fails to start|will not start|won'?t boot|boot failure|boot loop)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Automatic Repair loop", LocalRisk.Severe, new(@"\b(automatic repair|repair loop)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Blue screen", LocalRisk.Severe, new(@"\b(blue screen|bugcheck|stop error|bsod)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Data corruption", LocalRisk.Severe, new(@"\b(data corruption|data loss|corrupts? (files|data)|filesystem corruption)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Storage", LocalRisk.High, new(@"\b(storage|disk|bitlocker|drive (not|isn'?t) (accessible|recognized))\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Network connectivity", LocalRisk.High, new(@"\b(network connectivity|cannot connect|no network|vpn|wi-?fi)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Remote Desktop", LocalRisk.High, new(@"\b(remote desktop|rdp)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Authentication", LocalRisk.High, new(@"\b(authentication|sign-in|login|credential|kerberos)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Printing", LocalRisk.High, new(@"\b(print(er|ing)?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Security functionality", LocalRisk.High, new(@"\b(defender|security baseline|firewall|secure boot)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Application compatibility", LocalRisk.Moderate, new(@"\b(application compatibility|app(lication)? (crash|fails)|compatibility issue)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Performance", LocalRisk.Moderate, new(@"\b(performance|slow|high cpu)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("Update installation failure", LocalRisk.Moderate, new(@"\b(fails to install|installation fails|error 0x[0-9a-f]{6,8})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled))
    };

    internal static (LocalRisk Risk, string Category) Evaluate(UpdateAdvisory advisory)
    {
        string text = (advisory.Title ?? "") + "\n" + (advisory.Description ?? "");
        foreach (var rule in Rules)
        {
            if (rule.Pattern.IsMatch(text))
                return (rule.Risk, rule.Category);
        }
        return (LocalRisk.Informational, "General advisory");
    }
}
