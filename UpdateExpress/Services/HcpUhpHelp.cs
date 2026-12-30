namespace UpdateExpress.Services;

/// <summary>
/// Plain-language help for the Settings HCP and UHP status lines.
/// English is the lookup language; Norwegian is shown when the app language is Norwegian.
/// </summary>
internal static class HcpUhpHelp
{
    internal const string TitleEnglish = "HCP and UHP";
    internal const string TitleNorwegian = "HCP og UHP";

    internal const string BodyEnglish =
        "HCP is Hardware Compatibility Protection. It hides updates that do not match this PC.\n\n" +
        "The Settings line is OK when this PC's hardware and OS facts have been read. Otherwise it shows Unknown.\n\n" +
        "UHP is Update Health Protection. It checks Microsoft's known update problems against this PC.\n\n" +
        "Unknown means the app does not have a current Microsoft issue list, so it cannot say whether a known problem applies. That does not mean there are no known problems.";

    internal const string BodyNorwegian =
        "HCP er Hardware Compatibility Protection. Det skjuler oppdateringer som ikke passer denne PC-en.\n\n" +
        "Linjen under Innstillinger viser OK når maskinvare- og OS-opplysningene for denne PC-en er lest. Ellers viser den Ukjent.\n\n" +
        "UHP er Update Health Protection. Det sjekker Microsofts kjente oppdateringsproblemer mot denne PC-en.\n\n" +
        "Ukjent betyr at appen ikke har en gjeldende problemliste fra Microsoft, så den kan ikke si om et kjent problem gjelder. Det betyr ikke at det ikke finnes kjente problemer.";

    internal const string AutomationNameEnglish = "What HCP and UHP mean";
    internal const string AutomationNameNorwegian = "Hva HCP og UHP betyr";

    internal static string Title(bool norwegian) => norwegian ? TitleNorwegian : TitleEnglish;

    internal static string Body(bool norwegian) => norwegian ? BodyNorwegian : BodyEnglish;

    internal static string AutomationName(bool norwegian) => norwegian ? AutomationNameNorwegian : AutomationNameEnglish;
}
