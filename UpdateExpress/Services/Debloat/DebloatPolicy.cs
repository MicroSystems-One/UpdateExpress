namespace UpdateExpress.Services.Debloat;

/// <summary>
/// Allow and deny lists for Store/Appx Debloat. A package is offered only when it is
/// on the consumer allow list and not on the protected list. Unknown packages stay.
/// </summary>
internal static class DebloatPolicy
{
    private static readonly HashSet<string> AllowedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.BingNews",
        "Microsoft.BingWeather",
        "Microsoft.BingSearch",
        "Microsoft.BingFinance",
        "Microsoft.BingSports",
        "Microsoft.GetHelp",
        "Microsoft.Getstarted",
        "Microsoft.MicrosoftOfficeHub",
        "Microsoft.MicrosoftSolitaireCollection",
        "Microsoft.People",
        "Microsoft.WindowsFeedbackHub",
        "Microsoft.XboxApp",
        "Microsoft.GamingApp",
        "Microsoft.XboxGamingOverlay",
        "Microsoft.XboxGameOverlay",
        "Microsoft.ZuneMusic",
        "Microsoft.ZuneVideo",
        "Microsoft.YourPhone",
        "Microsoft.Todos",
        "Microsoft.PowerAutomateDesktop",
        "Microsoft.549981C3F5F10",
        "Clipchamp.Clipchamp",
        "Microsoft.Clipchamp",
        "Microsoft.WindowsMaps",
        "Microsoft.WindowsAlarms",
        "Microsoft.WindowsSoundRecorder",
        "Microsoft.MicrosoftStickyNotes",
        "Microsoft.WindowsCommunicationsApps",
        "Microsoft.OutlookForWindows",
        "MicrosoftTeams",
        "MSTeams",
        "Microsoft.SkypeApp",
        "Microsoft.MixedReality.Portal",
        "Microsoft.Microsoft3DViewer",
        "Microsoft.Print3D",
        "Microsoft.Wallet",
        "Microsoft.OneConnect",
        "Microsoft.Messaging",
        "Microsoft.Windows.DevHome",
        "Microsoft.Copilot",
        "Microsoft.MicrosoftJournal",
        "Microsoft.Whiteboard",
        "Microsoft.Office.OneNote",
        "Microsoft.MicrosoftPowerBIForWindows",
        "MicrosoftCorporationII.MicrosoftFamily",
        "MicrosoftWindows.Client.WebExperience",
        "SpotifyAB.SpotifyMusic",
        "Facebook.Facebook",
        "Facebook.InstagramBeta",
        "Facebook.Instagram",
        "BytedancePte.Ltd.TikTok",
        "Disney.37853FC22B2CE",
        "Amazon.com.Amazon",
        "AmazonVideo.PrimeVideo",
        "king.com.CandyCrushSaga",
        "king.com.CandyCrushSodaSaga",
        "king.com.BubbleWitch3Saga"
    };

    private static readonly string[] AllowedPrefixes =
    [
        "king.com.",
        "Disney.",
        "SpotifyAB.",
        "BytedancePte.Ltd.",
        "Facebook."
    ];

    private static readonly string[] ProtectedPrefixes =
    [
        "Microsoft.WindowsStore",
        "Microsoft.StorePurchaseApp",
        "Microsoft.DesktopAppInstaller",
        "Microsoft.Services.Store",
        "Microsoft.Winget.Source",
        "Microsoft.SecHealthUI",
        "Microsoft.Windows.SecHealthUI",
        "Microsoft.AAD.BrokerPlugin",
        "Microsoft.AccountsControl",
        "Microsoft.BioEnrollment",
        "Microsoft.CredDialogHost",
        "Microsoft.LockApp",
        "Microsoft.Win32WebViewHost",
        "Microsoft.Windows.ShellExperienceHost",
        "Microsoft.Windows.StartMenuExperienceHost",
        "Microsoft.Windows.CloudExperienceHost",
        "windows.immersivecontrolpanel",
        "Microsoft.Windows.Apprep.ChxApp",
        "Microsoft.ECApp",
        "Microsoft.Windows.OOBE",
        "Microsoft.Windows.ParentalControls",
        "Microsoft.Windows.PinningConfirmationDialog",
        "Microsoft.Windows.SecureAssessmentBrowser",
        "Microsoft.Windows.XGpuEjectDialog",
        "Microsoft.Windows.CapturePicker",
        "Microsoft.Windows.NarratorQuickStart",
        "Microsoft.Windows.PeopleExperienceHost",
        "Microsoft.Windows.PrintQueueActionCenter",
        "Microsoft.Windows.CallingShellApp",
        "Microsoft.Windows.AssignedAccessLockApp",
        "Microsoft.AsyncTextService",
        "Microsoft.LanguageExperiencePack",
        "Microsoft.WindowsAppRuntime",
        "MicrosoftCorporationII.WindowsAppRuntime",
        "Microsoft.UI.Xaml",
        "Microsoft.VCLibs",
        "Microsoft.NET.Native",
        "Microsoft.WinJS",
        "Microsoft.XboxIdentityProvider",
        "Microsoft.GamingServices",
        "Microsoft.XboxGameCallableUI",
        "Microsoft.XboxSpeechToTextOverlay",
        "Microsoft.Xbox.TCUI",
        "Microsoft.ApplicationCompatibilityEnhancements",
        "Microsoft.HEIFImageExtension",
        "Microsoft.HEVCVideoExtension",
        "Microsoft.WebMediaExtensions",
        "Microsoft.WebpImageExtension",
        "Microsoft.RawImageExtension",
        "Microsoft.VP9VideoExtensions",
        "Microsoft.MPEG2VideoExtension",
        "Microsoft.AV1VideoExtension",
        "Microsoft.AVCEncoderVideoExtension",
        "MicrosoftWindows.Client.CBS",
        "Microsoft.Windows.Photos",
        "Microsoft.WindowsCalculator",
        "Microsoft.WindowsNotepad",
        "Microsoft.Paint",
        "Microsoft.ScreenSketch",
        "Microsoft.WindowsTerminal",
        "Microsoft.MicrosoftEdge",
        "Microsoft.WindowsCamera",
        "MicrosoftWindows.CrossDevice",
        "Microsoft.Windows.Search",
        "Microsoft.Windows.StartMenuExperienceHost",
        "UpdateExpress",
        "MicroSystems"
    ];

    internal static bool IsProtected(DebloatInstalledApp app)
    {
        if (app.IsFramework || app.NonRemovable)
            return true;
        if (MatchesProtected(app.Name) || MatchesProtected(app.PackageFamilyName) || MatchesProtected(app.PackageFullName))
            return true;
        if (ContainsUpdateExpress(app.Name) || ContainsUpdateExpress(app.PackageFamilyName) || ContainsUpdateExpress(app.Publisher))
            return true;
        return false;
    }

    internal static bool IsOffered(DebloatInstalledApp app)
    {
        if (string.IsNullOrWhiteSpace(app.Name) || string.IsNullOrWhiteSpace(app.PackageFullName))
            return false;
        if (IsProtected(app))
            return false;
        return IsAllowedName(app.Name);
    }

    internal static string ReasonEnglish(DebloatInstalledApp app)
    {
        string name = app.Name;
        if (StartsWithAny(name, "Microsoft.Bing", "MicrosoftWindows.Client.WebExperience"))
            return "Preinstalled news, weather, search, or widgets content.";
        if (StartsWithAny(name, "Microsoft.Xbox", "Microsoft.GamingApp", "Microsoft.MicrosoftSolitaireCollection"))
            return "Preinstalled gaming or entertainment app.";
        if (StartsWithAny(name, "Microsoft.Zune", "Clipchamp", "Microsoft.Clipchamp"))
            return "Preinstalled media app.";
        if (StartsWithAny(name, "MicrosoftTeams", "MSTeams", "Microsoft.SkypeApp", "Microsoft.YourPhone", "Microsoft.WindowsCommunicationsApps", "Microsoft.OutlookForWindows"))
            return "Preinstalled communication app.";
        if (StartsWithAny(name, "king.com.", "Disney.", "SpotifyAB.", "BytedancePte.Ltd.", "Facebook.", "Amazon"))
            return "Preinstalled consumer app from the Store.";
        return "Preinstalled consumer app that Windows can reinstall from the Store.";
    }

    internal static IReadOnlyList<DebloatOffer> OfferFrom(IEnumerable<DebloatInstalledApp> installed)
    {
        var offers = new List<DebloatOffer>();
        foreach (var app in installed)
        {
            if (!IsOffered(app)) continue;
            offers.Add(new DebloatOffer { App = app, ReasonEnglish = ReasonEnglish(app) });
        }
        return offers;
    }

    private static bool IsAllowedName(string name)
    {
        if (AllowedNames.Contains(name)) return true;
        foreach (string prefix in AllowedPrefixes)
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool MatchesProtected(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        foreach (string prefix in ProtectedPrefixes)
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || value.Contains(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool ContainsUpdateExpress(string value) =>
        !string.IsNullOrWhiteSpace(value)
        && (value.Contains("UpdateExpress", StringComparison.OrdinalIgnoreCase)
            || value.Contains("Update Express", StringComparison.OrdinalIgnoreCase));

    private static bool StartsWithAny(string name, params string[] prefixes)
    {
        foreach (string prefix in prefixes)
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
