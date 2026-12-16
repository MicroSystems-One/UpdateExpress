namespace UpdateExpress.Services;

/// <summary>
/// Short click-to-read explanations for the Maintenance &amp; Automation page.
/// Keys match the Tag on each info button.
/// </summary>
internal static class MaintenanceHelp
{
    private readonly record struct Topic(string TitleEn, string BodyEn, string TitleNo, string BodyNo);

    private static readonly Dictionary<string, Topic> Topics = new(StringComparer.OrdinalIgnoreCase)
    {
        ["profile"] = new(
            "Profile",
            "A profile fills this form with a recommended draft. Nothing is saved until you press Save changes after reviewing it.",
            "Profil",
            "En profil fyller skjemaet med et anbefalt utkast. Ingenting lagres før du trykker Lagre endringer etter at du har sett over det."),
        ["scheduledMaintenance"] = new(
            "Enable scheduled maintenance",
            "Turns on the shared installation schedule for critical, general, driver and application updates. Defender signatures can still update on their own interval.",
            "Aktiver planlagt vedlikehold",
            "Slår på den felles installasjonsplanen for kritiske, generelle, driver- og programvareoppdateringer. Defender-signaturer kan fortsatt oppdateres på eget intervall."),
        ["activeHours"] = new(
            "Active working hours",
            "The period when people normally use this PC. Automatic restart outside working hours waits until after this window. Use HH:mm, for example 08:00.",
            "Aktiv arbeidstid",
            "Perioden når PC-en normalt er i bruk. Automatisk omstart utenom arbeidstid venter til etter dette vinduet. Bruk TT:MM, for eksempel 08:00."),
        ["installDays"] = new(
            "Installation days",
            "Weekdays when scheduled installs may run. Combined with the preferred installation time.",
            "Installasjonsdager",
            "Ukedager når planlagte installasjoner kan kjøre. Kombineres med foretrukket installasjonstid."),
        ["installTime"] = new(
            "Preferred installation time",
            "The shared clock for critical, general, driver and application installs. Type digits such as 1730 to get 17:30.",
            "Foretrukket installasjonstid",
            "Felles klokkeslett for kritiske, generelle, driver- og programinstallasjoner. Skriv sifre som 1730 for å få 17:30."),
        ["allowDuringWork"] = new(
            "Allow installation during working hours",
            "Required when the installation time falls inside the working hours. Without it, Save changes asks you to move the time or turn this on.",
            "Tillat installasjon i arbeidstiden",
            "Kreves når installasjonstiden ligger i arbeidstiden. Uten den ber Lagre endringer deg om å flytte tidspunktet eller slå dette på."),
        ["defender"] = new(
            "Microsoft Defender signatures",
            "When enabled, the agent checks for Defender signature updates on the chosen interval and can install them automatically. This does not wait for the shared installation clock.",
            "Microsoft Defender-signaturer",
            "Når dette er på, søker agenten etter Defender-signaturoppdateringer på valgt intervall og kan installere dem automatisk. Dette venter ikke på det felles installasjonsklokkeslettet."),
        ["defenderInterval"] = new(
            "Defender check interval",
            "How often the agent looks for Defender signature updates. Installation can happen on the same cadence.",
            "Defender-sjekkintervall",
            "Hvor ofte agenten ser etter Defender-signaturoppdateringer. Installasjon kan skje i samme rytme."),
        ["critical"] = new(
            "Critical Windows updates",
            "When enabled, the agent looks for critical Windows updates on the check interval, downloads them in the background, and asks before install at the shared installation time.",
            "Kritiske Windows-oppdateringer",
            "Når dette er på, søker agenten etter kritiske Windows-oppdateringer på sjekkintervallet, laster dem ned i bakgrunnen og spør før installasjon på det felles klokkeslettet."),
        ["criticalInterval"] = new(
            "Critical check interval",
            "How often the agent looks for critical Windows updates. Installation still uses the schedule above.",
            "Sjekkintervall for kritiske oppdateringer",
            "Hvor ofte agenten ser etter kritiske Windows-oppdateringer. Installasjon følger fortsatt planen ovenfor."),
        ["general"] = new(
            "General Windows updates",
            "When enabled, the agent looks for general Windows updates on the check interval, downloads them in the background, and asks before install at the shared installation time.",
            "Generelle Windows-oppdateringer",
            "Når dette er på, søker agenten etter generelle Windows-oppdateringer på sjekkintervallet, laster dem ned i bakgrunnen og spør før installasjon på det felles klokkeslettet."),
        ["generalInterval"] = new(
            "General check interval",
            "How often the agent looks for general Windows updates. Installation still uses the schedule above.",
            "Sjekkintervall for generelle oppdateringer",
            "Hvor ofte agenten ser etter generelle Windows-oppdateringer. Installasjon følger fortsatt planen ovenfor."),
        ["drivers"] = new(
            "Drivers",
            "When enabled, assigned Windows drivers download in the background and ask before install. Firmware and BIOS stay manual.",
            "Drivere",
            "Når dette er på, lastes tildelte Windows-drivere ned i bakgrunnen og det spørres før installasjon. Fastvare og BIOS forblir manuelle."),
        ["driversInterval"] = new(
            "Driver check interval",
            "How often the agent looks for driver updates. Installation still uses the shared schedule.",
            "Sjekkintervall for drivere",
            "Hvor ofte agenten ser etter driveroppdateringer. Installasjon følger fortsatt den felles planen."),
        ["applications"] = new(
            "Applications",
            "When enabled, WinGet upgrades ask before install at the shared installation time.",
            "Programmer",
            "Når dette er på, spør WinGet-oppgraderinger før installasjon på det felles klokkeslettet."),
        ["applicationsInterval"] = new(
            "Application check interval",
            "How often the agent looks for application upgrades. Installation still uses the shared schedule.",
            "Sjekkintervall for programmer",
            "Hvor ofte agenten ser etter programvareoppgraderinger. Installasjon følger fortsatt den felles planen."),
        ["firmware"] = new(
            "BIOS and firmware",
            "Firmware and BIOS installation stays manual. This switch cannot enable automatic firmware installs, and saving still keeps that off.",
            "BIOS og fastvare",
            "Installasjon av fastvare og BIOS forblir manuell. Denne bryteren kan ikke slå på automatisk fastvare, og lagring beholder det av."),
        ["rebootNever"] = new(
            "Never restart automatically",
            "Update Express will not start a restart on its own. Someone must choose restart when Windows requires it.",
            "Aldri omstart automatisk",
            "Update Express starter ikke omstart av seg selv. Noen må velge omstart når Windows krever det."),
        ["rebootAsk"] = new(
            "Always ask before restarting",
            "When a restart is required after updates, Update Express shows a notice and asks before restarting.",
            "Spør alltid før omstart",
            "Når omstart kreves etter oppdateringer, viser Update Express et varsel og spør før omstart."),
        ["rebootOutside"] = new(
            "Restart outside working hours",
            "If a restart is required during working hours, it is deferred until after the working-hours window. Outside that window, the restart notice still appears.",
            "Omstart utenom arbeidstid",
            "Hvis omstart kreves i arbeidstiden, utsettes den til etter arbeidstidsvinduet. Utenfor vinduet vises fortsatt omstartsvarselet."),
        ["rebootCountdown"] = new(
            "Restart notification",
            "How long the restart countdown notice waits before restarting, when automatic restart is allowed.",
            "Omstartsvarsel",
            "Hvor lenge nedtellingen for omstart venter før omstart, når automatisk omstart er tillatt."),
        ["hcp"] = new(
            "Hardware compatibility (HCP)",
            "Always on. Updates that do not match this PC stay hidden, and firmware without a safe identity is rejected before install. You cannot turn this off here.",
            "Maskinvarekompatibilitet (HCP)",
            "Alltid på. Oppdateringer som ikke passer denne PC-en holdes skjult, og fastvare uten sikker identitet avvises før installasjon. Du kan ikke slå dette av her."),
        ["uhp"] = new(
            "Enable advisory monitoring",
            "Turns Microsoft known-issue checks on or off. When no issue list is available, Update Express says so honestly and does not claim there are no problems. Firmware compatibility stays on.",
            "Aktiver rådgivningsovervåking",
            "Slår Microsofts kjente-problem-sjekker av eller på. Når ingen problemliste er tilgjengelig, sier Update Express det ærlig og hevder ikke at det ikke finnes problemer. Fastvarekompatibilitet forblir på."),
        ["uhpInterval"] = new(
            "Advisory refresh interval",
            "How often Update Express tries to refresh Microsoft advisory information, between 15 minutes and 24 hours.",
            "Oppdateringsintervall for rådgivning",
            "Hvor ofte Update Express prøver å hente Microsofts rådgivningsinformasjon, mellom 15 minutter og 24 timer."),
        ["notifyAvailable"] = new(
            "Available updates",
            "Shows a notice when updates are ready for attention.",
            "Tilgjengelige oppdateringer",
            "Viser et varsel når oppdateringer trenger oppmerksomhet."),
        ["notifyScheduled"] = new(
            "Scheduled maintenance",
            "Shows the scheduled-maintenance reminder for the shared installation time.",
            "Planlagt vedlikehold",
            "Viser påminnelsen om planlagt vedlikehold for det felles installasjonsklokkeslettet."),
        ["notifyRestart"] = new(
            "Restart required",
            "Shows a notice when Windows needs a restart after updates.",
            "Omstart kreves",
            "Viser et varsel når Windows trenger omstart etter oppdateringer."),
        ["notifyKnown"] = new(
            "Known update issues",
            "Shows a notice when Microsoft advisory data indicates a relevant known issue.",
            "Kjente oppdateringsproblemer",
            "Viser et varsel når Microsofts rådgivning peker på et relevant kjent problem."),
        ["notifyRemediation"] = new(
            "Available remediation",
            "Shows a notice when a resolving update or documented mitigation becomes available.",
            "Tilgjengelig feilretting",
            "Viser et varsel når en feilrettingsoppdatering eller dokumentert midlertidig løsning blir tilgjengelig."),
        ["notifyInstallFail"] = new(
            "Installation failures",
            "Shows a notice when an update installation fails.",
            "Installasjonsfeil",
            "Viser et varsel når en oppdateringsinstallasjon feiler."),
        ["notifyAgentFail"] = new(
            "Critical background agent failures",
            "Shows a notice when the background agent hits a critical failure that needs attention.",
            "Kritiske feil i bakgrunnsagenten",
            "Viser et varsel når bakgrunnsagenten får en kritisk feil som trenger oppmerksomhet."),
        ["notifyTest"] = new(
            "Test notification",
            "Opens the reminder dialog so you can verify that notices appear. It still works when scheduled-maintenance reminders are off.",
            "Testvarsel",
            "Åpner påminnelsesdialogen så du kan kontrollere at varsler vises. Den fungerer fortsatt når påminnelser om planlagt vedlikehold er av."),
        ["notifyHistory"] = new(
            "Notification history",
            "Shows earlier maintenance and reminder notices stored on this PC.",
            "Varselhistorikk",
            "Viser tidligere vedlikeholds- og påminnelsesvarsler lagret på denne PC-en."),
        ["windowsMonitor"] = new(
            "Windows Update discovery interval",
            "How often the tray agent looks for pending Windows updates. This is separate from the category installation schedule. OEM catalogs have no separate timer.",
            "Søkintervall for Windows Update",
            "Hvor ofte bakgrunnsagenten ser etter ventende Windows-oppdateringer. Dette er atskilt fra installasjonsplanen per kategori. OEM-kataloger har ingen egen tidsbryter."),
        ["verboseLogging"] = new(
            "Background agent diagnostics",
            "Writes extra agent activity to the local verbose log. Ordinary install steps are always logged.",
            "Diagnostikk for bakgrunnsagent",
            "Skriver ekstra agentaktivitet til den lokale detaljloggen. Vanlige installasjonssteg logges alltid."),
        ["saveChanges"] = new(
            "Save changes",
            "Writes the policy and schedule files with what you see in the form. Existing restart permission is kept as shown.",
            "Lagre endringer",
            "Skriver policy- og planfilene med det du ser i skjemaet. Eksisterende omstartstillatelse beholdes slik den står."),
        ["cancelChanges"] = new(
            "Cancel changes",
            "Reloads the form from the saved files and discards unsaved edits.",
            "Avbryt endringer",
            "Laster skjemaet på nytt fra lagrede filer og forkaster ulagrede endringer."),
        ["restoreDefaults"] = new(
            "Restore defaults",
            "Shows the default settings in the form only. Nothing is saved until you press Save changes.",
            "Tilbakestill til standard",
            "Viser standardinnstillingene bare i skjemaet. Ingenting lagres før du trykker Lagre endringer."),
        ["updateUntilCurrent"] = new(
            "Complete Windows Update",
            "Runs rounds of Windows updates until the PC is current or the cycle stops. Drivers, firmware and feature updates stay outside this loop. Restart still follows the restart policy.",
            "Fullstendig Windows-oppdatering",
            "Kjører runder med Windows-oppdateringer til PC-en er ajour eller syklusen stopper. Drivere, fastvare og funksjonsoppdateringer står utenfor denne løkken. Omstart følger fortsatt omstartspolicyen.")
    };

    internal static bool TryGet(string? key, bool norwegian, out string title, out string body)
    {
        title = "";
        body = "";
        if (string.IsNullOrWhiteSpace(key) || !Topics.TryGetValue(key.Trim(), out var topic))
            return false;
        title = norwegian ? topic.TitleNo : topic.TitleEn;
        body = norwegian ? topic.BodyNo : topic.BodyEn;
        return true;
    }
}
