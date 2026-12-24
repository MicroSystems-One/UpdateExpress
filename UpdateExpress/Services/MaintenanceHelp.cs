namespace UpdateExpress.Services;

/// <summary>
/// Short click-to-read explanations for the Maintenance &amp; Automation page.
/// Keys match the Tag on each info button. Each body ends with a concrete example.
/// </summary>
internal static class MaintenanceHelp
{
    private readonly record struct Topic(string TitleEn, string BodyEn, string TitleNo, string BodyNo);

    private static readonly Dictionary<string, Topic> Topics = new(StringComparer.OrdinalIgnoreCase)
    {
        ["profile"] = new(
            "Profile",
            "A profile fills this form with a recommended draft. Nothing is saved until you press Save changes after reviewing it.\n\n" +
            "Example: Choose Business, press Review profile, accept the draft, then Save changes. Until then the saved schedule is unchanged.",
            "Profil",
            "En profil fyller skjemaet med et anbefalt utkast. Ingenting lagres før du trykker Lagre endringer etter at du har sett over det.\n\n" +
            "Eksempel: Velg Bedrift, trykk Se over profil, godta utkastet, og trykk deretter Lagre endringer. Frem til da er den lagrede planen uendret."),
        ["scheduledMaintenance"] = new(
            "Enable scheduled maintenance",
            "Turns on the shared installation schedule for critical, general, driver and application updates. Defender signatures can still update on their own interval. The dashboard “Next install window (schedule)” follows this plan; postponing a restart countdown does not move it.\n\n" +
            "Example: On with Mon–Fri at 17:00 — critical updates may be offered at 17:00 on weekdays. Off — those installs wait for a manual start.",
            "Aktiver planlagt vedlikehold",
            "Slår på den felles installasjonsplanen for kritiske, generelle, driver- og programvareoppdateringer. Defender-signaturer kan fortsatt oppdateres på eget intervall. Dashboardteksten «Neste installasjonsvindu (plan)» følger denne planen; å utsette en omstartsnedtelling flytter den ikke.\n\n" +
            "Eksempel: På med man–fre kl. 17:00 — kritiske oppdateringer kan tilbys kl. 17:00 på hverdager. Av — disse installasjonene venter på manuell start."),
        ["activeHours"] = new(
            "Active working hours",
            "The period when people normally use this PC. Automatic restart outside working hours waits until after this window. Choose hour and minutes in 15-minute steps (00 / 15 / 30 / 45).\n\n" +
            "Example: 08:00–16:00. A restart required at 14:00 is deferred until 16:00 when restart outside working hours is selected.",
            "Aktiv arbeidstid",
            "Perioden når PC-en normalt er i bruk. Automatisk omstart utenom arbeidstid venter til etter dette vinduet. Velg time og minutter i 15-minutters steg (00 / 15 / 30 / 45).\n\n" +
            "Eksempel: 08:00–16:00. Omstart som kreves kl. 14:00 utsettes til 16:00 når omstart utenom arbeidstid er valgt."),
        ["installDays"] = new(
            "Installation days",
            "Weekdays when scheduled installs may run. Combined with the preferred installation time.\n\n" +
            "Example: Only Mon–Fri selected and time 17:00 — installs are not offered on Saturday or Sunday.",
            "Installasjonsdager",
            "Ukedager når planlagte installasjoner kan kjøre. Kombineres med foretrukket installasjonstid.\n\n" +
            "Eksempel: Bare man–fre er valgt og tiden er 17:00 — installasjon tilbys ikke lørdag eller søndag."),
        ["installTime"] = new(
            "Preferred installation time",
            "The shared clock for critical, general, driver and application installs. Choose hour and minutes in 15-minute steps (00 / 15 / 30 / 45). This is the install schedule window on the dashboard, not the restart postpone timer.\n\n" +
            "Example: 17:00 with Mon–Fri — the agent may ask to install around 17:00 on those days. 17:15 is also available from the minute dropdown.",
            "Foretrukket installasjonstid",
            "Felles klokkeslett for kritiske, generelle, driver- og programinstallasjoner. Velg time og minutter i 15-minutters steg (00 / 15 / 30 / 45). Dette er installasjonsvinduet på dashbordet, ikke omstartsutsettelsen.\n\n" +
            "Eksempel: 17:00 med man–fre — agenten kan spørre om installasjon rundt kl. 17:00 disse dagene. 17:15 er også tilgjengelig fra minuttene."),
        ["allowDuringWork"] = new(
            "Allow installation during working hours",
            "Required when the installation time falls inside the working hours. Without it, Save changes asks you to move the time or turn this on.\n\n" +
            "Example: Working hours 08:00–16:00 and install time 12:00 — Save changes is blocked until this is on, or you move the time to 17:00.",
            "Tillat installasjon i arbeidstiden",
            "Kreves når installasjonstiden ligger i arbeidstiden. Uten den ber Lagre endringer deg om å flytte tidspunktet eller slå dette på.\n\n" +
            "Eksempel: Arbeidstid 08:00–16:00 og installasjonstid 12:00 — Lagre endringer blokkeres til dette er på, eller du flytter tiden til 17:00."),
        ["defender"] = new(
            "Microsoft Defender signatures",
            "When enabled, the agent checks for Defender signature updates on the chosen interval and can install them automatically. This does not wait for the shared installation clock.\n\n" +
            "Example: Enabled with a 1-hour interval — new virus definitions can install during the day without waiting for 17:00.",
            "Microsoft Defender-signaturer",
            "Når dette er på, søker agenten etter Defender-signaturoppdateringer på valgt intervall og kan installere dem automatisk. Dette venter ikke på det felles installasjonsklokkeslettet.\n\n" +
            "Eksempel: På med 1 times intervall — nye virusdefinisjoner kan installeres på dagtid uten å vente til kl. 17:00."),
        ["defenderInterval"] = new(
            "Defender check interval",
            "How often the agent looks for Defender signature updates. Installation can happen on the same cadence.\n\n" +
            "Example: 15 minutes — the agent looks about four times an hour. 24 hours — about once per day.",
            "Defender-sjekkintervall",
            "Hvor ofte agenten ser etter Defender-signaturoppdateringer. Installasjon kan skje i samme rytme.\n\n" +
            "Eksempel: 15 minutter — agenten ser omtrent fire ganger i timen. 24 timer — omtrent én gang per dag."),
        ["critical"] = new(
            "Critical Windows updates",
            "When enabled, the agent looks for critical Windows updates on the check interval, downloads them in the background, and asks before install at the shared installation time.\n\n" +
            "Example: A security update is found at noon, downloads quietly, then you are asked at 17:00 whether to install.",
            "Kritiske Windows-oppdateringer",
            "Når dette er på, søker agenten etter kritiske Windows-oppdateringer på sjekkintervallet, laster dem ned i bakgrunnen og spør før installasjon på det felles klokkeslettet.\n\n" +
            "Eksempel: En sikkerhetsoppdatering finnes kl. 12, lastes stille ned, og du blir spurt kl. 17:00 om den skal installeres."),
        ["criticalInterval"] = new(
            "Critical check interval",
            "How often the agent looks for critical Windows updates. Installation still uses the schedule above.\n\n" +
            "Example: 24 hours — a new critical update may be noticed the next day, then offered at the next 17:00 window.",
            "Sjekkintervall for kritiske oppdateringer",
            "Hvor ofte agenten ser etter kritiske Windows-oppdateringer. Installasjon følger fortsatt planen ovenfor.\n\n" +
            "Eksempel: 24 timer — en ny kritisk oppdatering kan oppdages neste dag, og tilbys deretter i neste 17:00-vindu."),
        ["general"] = new(
            "General Windows updates",
            "When enabled, the agent looks for general Windows updates on the check interval, downloads them in the background, and asks before install at the shared installation time.\n\n" +
            "Example: A quality update downloads during the day; install is still offered at the shared clock, not immediately.",
            "Generelle Windows-oppdateringer",
            "Når dette er på, søker agenten etter generelle Windows-oppdateringer på sjekkintervallet, laster dem ned i bakgrunnen og spør før installasjon på det felles klokkeslettet.\n\n" +
            "Eksempel: En kvalitetsoppdatering lastes ned på dagtid; installasjon tilbys fortsatt ved det felles klokkeslettet, ikke med en gang."),
        ["generalInterval"] = new(
            "General check interval",
            "How often the agent looks for general Windows updates. Installation still uses the schedule above.\n\n" +
            "Example: 7 days — the agent looks about once a week. Installation still follows Mon–Fri at 17:00 if that is your schedule.",
            "Sjekkintervall for generelle oppdateringer",
            "Hvor ofte agenten ser etter generelle Windows-oppdateringer. Installasjon følger fortsatt planen ovenfor.\n\n" +
            "Eksempel: 7 dager — agenten ser omtrent én gang i uken. Installasjon følger fortsatt man–fre kl. 17:00 hvis det er planen din."),
        ["drivers"] = new(
            "Drivers",
            "When enabled, assigned Windows drivers download in the background and ask before install. Firmware and BIOS stay manual.\n\n" +
            "Example: A graphics driver is offered and asks before install. A BIOS package still requires a manual choice.",
            "Drivere",
            "Når dette er på, lastes tildelte Windows-drivere ned i bakgrunnen og det spørres før installasjon. Fastvare og BIOS forblir manuelle.\n\n" +
            "Eksempel: En grafikdriver tilbys og spør før installasjon. En BIOS-pakke krever fortsatt et manuelt valg."),
        ["driversInterval"] = new(
            "Driver check interval",
            "How often the agent looks for driver updates. Installation still uses the shared schedule.\n\n" +
            "Example: 24 hours — driver checks about once per day. Install still waits for the shared installation time.",
            "Sjekkintervall for drivere",
            "Hvor ofte agenten ser etter driveroppdateringer. Installasjon følger fortsatt den felles planen.\n\n" +
            "Eksempel: 24 timer — driversøk omtrent én gang per dag. Installasjon venter fortsatt på det felles klokkeslettet."),
        ["applications"] = new(
            "Applications",
            "When enabled, WinGet upgrades ask before install at the shared installation time.\n\n" +
            "Example: A browser upgrade is found during the day; you are asked at 17:00 before it installs.",
            "Programmer",
            "Når dette er på, spør WinGet-oppgraderinger før installasjon på det felles klokkeslettet.\n\n" +
            "Eksempel: En nettleseroppgradering finnes på dagtid; du blir spurt kl. 17:00 før den installeres."),
        ["applicationsInterval"] = new(
            "Application check interval",
            "How often the agent looks for application upgrades. Installation still uses the shared schedule.\n\n" +
            "Example: 4 hours — WinGet is checked several times a day. Install still follows the shared clock.",
            "Sjekkintervall for programmer",
            "Hvor ofte agenten ser etter programvareoppgraderinger. Installasjon følger fortsatt den felles planen.\n\n" +
            "Eksempel: 4 timer — WinGet sjekkes flere ganger om dagen. Installasjon følger fortsatt det felles klokkeslettet."),
        ["firmware"] = new(
            "BIOS and firmware",
            "Firmware and BIOS installation stays manual. This switch cannot enable automatic firmware installs, and saving still keeps that off.\n\n" +
            "Example: A Lenovo Flash BIOS update appears in the list, but you must start it yourself. The locked switch cannot turn automation on.",
            "BIOS og fastvare",
            "Installasjon av fastvare og BIOS forblir manuell. Denne bryteren kan ikke slå på automatisk fastvare, og lagring beholder det av.\n\n" +
            "Eksempel: En Lenovo Flash BIOS-oppdatering vises i listen, men du må starte den selv. Den låste bryteren kan ikke slå på automatisering."),
        ["rebootNever"] = new(
            "Never restart automatically",
            "Update Express will not start a restart on its own. Someone must choose restart when Windows requires it.\n\n" +
            "Example: After an update that needs a restart, the PC keeps running until you restart it yourself.",
            "Aldri omstart automatisk",
            "Update Express starter ikke omstart av seg selv. Noen må velge omstart når Windows krever det.\n\n" +
            "Eksempel: Etter en oppdatering som krever omstart, fortsetter PC-en å kjøre til du restarter den selv."),
        ["rebootAsk"] = new(
            "Always ask before restarting",
            "When a restart is required after updates, Update Express shows a notice and asks before restarting.\n\n" +
            "Example: At 17:30 after install, a countdown notice appears so you can stop or postpone before restart.",
            "Spør alltid før omstart",
            "Når omstart kreves etter oppdateringer, viser Update Express et varsel og spør før omstart.\n\n" +
            "Eksempel: Kl. 17:30 etter installasjon vises et nedtellingsvarsel, så du kan stoppe eller utsette før omstart."),
        ["rebootOutside"] = new(
            "Restart outside working hours",
            "If a restart is required during working hours, it is deferred until after the working-hours window. Outside that window, the restart notice still appears.\n\n" +
            "Example: Working hours 08:00–16:00 and restart needed at 15:00 — restart is planned for about 16:00, not during the meeting.",
            "Omstart utenom arbeidstid",
            "Hvis omstart kreves i arbeidstiden, utsettes den til etter arbeidstidsvinduet. Utenfor vinduet vises fortsatt omstartsvarselet.\n\n" +
            "Eksempel: Arbeidstid 08:00–16:00 og omstart trengs kl. 15:00 — omstart planlegges rundt kl. 16:00, ikke midt i møtet."),
        ["rebootCountdown"] = new(
            "Restart notification",
            "How long the restart countdown notice waits before restarting, when automatic restart is allowed. Postpone on that notice moves the restart 30 minutes; it does not change the next install window on the dashboard.\n\n" +
            "Example: 5 minutes — the notice counts down for five minutes; Postpone moves the restart 30 minutes out.",
            "Omstartsvarsel",
            "Hvor lenge nedtellingen for omstart venter før omstart, når automatisk omstart er tillatt. Utsett på det varselet flytter omstarten 30 minutter; det endrer ikke neste installasjonsvindu på dashbordet.\n\n" +
            "Eksempel: 5 minutter — varselet teller ned i fem minutter; Utsett flytter omstarten 30 minutter frem."),
        ["hcp"] = new(
            "Hardware compatibility (HCP)",
            "Always on. Updates that do not match this PC stay hidden, and firmware without a safe identity is rejected before install. You cannot turn this off here.\n\n" +
            "Example: A Lenovo BIOS for another machine type stays hidden. A matching Windows security update still appears.",
            "Maskinvarekompatibilitet (HCP)",
            "Alltid på. Oppdateringer som ikke passer denne PC-en holdes skjult, og fastvare uten sikker identitet avvises før installasjon. Du kan ikke slå dette av her.\n\n" +
            "Eksempel: En Lenovo BIOS for en annen maskintype forblir skjult. En passende Windows-sikkerhetsoppdatering vises fortsatt."),
        ["uhp"] = new(
            "Enable advisory monitoring",
            "Turns Microsoft known-issue checks on or off. When no issue list is available, Update Express says so honestly and does not claim there are no problems. Firmware compatibility stays on.\n\n" +
            "Example: On without an issue list — the header shows UHP unavailable / not checked. Off — advisory refresh stops, but HCP still filters firmware.",
            "Aktiver rådgivningsovervåking",
            "Slår Microsofts kjente-problem-sjekker av eller på. Når ingen problemliste er tilgjengelig, sier Update Express det ærlig og hevder ikke at det ikke finnes problemer. Fastvarekompatibilitet forblir på.\n\n" +
            "Eksempel: På uten problemliste — toppteksten viser UHP utilgjengelig / ikke kontrollert. Av — rådgivningsoppdatering stopper, men HCP filtrerer fortsatt fastvare."),
        ["uhpInterval"] = new(
            "Advisory refresh interval",
            "How often Update Express tries to refresh Microsoft advisory information, between 15 minutes and 24 hours.\n\n" +
            "Example: 1 hour — about once per hour when monitoring is on. 24 hours — about once per day.",
            "Oppdateringsintervall for rådgivning",
            "Hvor ofte Update Express prøver å hente Microsofts rådgivningsinformasjon, mellom 15 minutter og 24 timer.\n\n" +
            "Eksempel: 1 time — omtrent én gang i timen når overvåking er på. 24 timer — omtrent én gang per dag."),
        ["notifyAvailable"] = new(
            "Available updates",
            "Shows a notice when updates are ready for attention.\n\n" +
            "Example: On — a balloon can appear when new updates are listed. Off — that balloon stays quiet.",
            "Tilgjengelige oppdateringer",
            "Viser et varsel når oppdateringer trenger oppmerksomhet.\n\n" +
            "Eksempel: På — en ballong kan dukke opp når nye oppdateringer listes. Av — den ballongen forblir stille."),
        ["notifyScheduled"] = new(
            "Scheduled maintenance",
            "Shows the scheduled-maintenance reminder for the shared installation time.\n\n" +
            "Example: On with install at 17:00 — a reminder can appear before that time. Off — no scheduled-maintenance reminder balloon.",
            "Planlagt vedlikehold",
            "Viser påminnelsen om planlagt vedlikehold for det felles installasjonsklokkeslettet.\n\n" +
            "Eksempel: På med installasjon kl. 17:00 — en påminnelse kan komme før det tidspunktet. Av — ingen ballong for planlagt vedlikehold."),
        ["notifyRestart"] = new(
            "Restart required",
            "Shows a notice when Windows needs a restart after updates.\n\n" +
            "Example: On — after an update that needs reboot, you get a restart notice. Off — that notice is suppressed.",
            "Omstart kreves",
            "Viser et varsel når Windows trenger omstart etter oppdateringer.\n\n" +
            "Eksempel: På — etter en oppdatering som krever omstart, får du et omstartsvarsel. Av — det varselet undertrykkes."),
        ["notifyKnown"] = new(
            "Known update issues",
            "Shows a notice when Microsoft advisory data indicates a relevant known issue.\n\n" +
            "Example: On — a matching known issue can raise a tray notice. Off — known-issue balloons are hidden.",
            "Kjente oppdateringsproblemer",
            "Viser et varsel når Microsofts rådgivning peker på et relevant kjent problem.\n\n" +
            "Eksempel: På — et matchende kjent problem kan gi et varsel i systemstatusfeltet. Av — ballonger for kjente problemer skjules."),
        ["notifyRemediation"] = new(
            "Available remediation",
            "Shows a notice when a resolving update or documented mitigation becomes available.\n\n" +
            "Example: On — when a fixing KB becomes available, you can get a remediation notice. Off — those notices stay off.",
            "Tilgjengelig feilretting",
            "Viser et varsel når en feilrettingsoppdatering eller dokumentert midlertidig løsning blir tilgjengelig.\n\n" +
            "Eksempel: På — når en feilrettings-KB blir tilgjengelig, kan du få et feilrettingsvarsel. Av — disse varslene forblir av."),
        ["notifyInstallFail"] = new(
            "Installation failures",
            "Shows a notice when an update installation fails.\n\n" +
            "Example: On — a failed Windows update install can show an error balloon. Off — that failure balloon is not shown.",
            "Installasjonsfeil",
            "Viser et varsel når en oppdateringsinstallasjon feiler.\n\n" +
            "Eksempel: På — en mislykket Windows-installasjon kan vise en feilballong. Av — den feilballongen vises ikke."),
        ["notifyAgentFail"] = new(
            "Critical background agent failures",
            "Shows a notice when the background agent hits a critical failure that needs attention.\n\n" +
            "Example: On — a critical agent fault can raise a notice even when the main window is closed. Off — those agent notices stay quiet.",
            "Kritiske feil i bakgrunnsagenten",
            "Viser et varsel når bakgrunnsagenten får en kritisk feil som trenger oppmerksomhet.\n\n" +
            "Eksempel: På — en kritisk agentfeil kan varsle selv når hovedvinduet er lukket. Av — disse agentvarslene forblir stille."),
        ["notifyTest"] = new(
            "Test notification",
            "Opens the reminder dialog so you can verify that notices appear. It still works when scheduled-maintenance reminders are off.\n\n" +
            "Example: Press Test notification — the reminder window opens even if Scheduled maintenance is off.",
            "Testvarsel",
            "Åpner påminnelsesdialogen så du kan kontrollere at varsler vises. Den fungerer fortsatt når påminnelser om planlagt vedlikehold er av.\n\n" +
            "Eksempel: Trykk Testvarsel — påminnelsesvinduet åpnes selv om Planlagt vedlikehold er av."),
        ["notifyHistory"] = new(
            "Notification history",
            "Shows earlier maintenance and reminder notices stored on this PC.\n\n" +
            "Example: Press Notification history to see yesterday’s scheduled-maintenance reminder text again.",
            "Varselhistorikk",
            "Viser tidligere vedlikeholds- og påminnelsesvarsler lagret på denne PC-en.\n\n" +
            "Eksempel: Trykk Varselhistorikk for å se teksten fra gårsdagens påminnelse om planlagt vedlikehold på nytt."),
        ["windowsMonitor"] = new(
            "Windows Update discovery interval",
            "How often the tray agent looks for pending Windows updates. This is separate from the category installation schedule. OEM catalogs have no separate timer.\n\n" +
            "Example: 6 hours — the tray looks about four times a day for pending WUA updates, independent of the 17:00 install clock.",
            "Søkintervall for Windows Update",
            "Hvor ofte bakgrunnsagenten ser etter ventende Windows-oppdateringer. Dette er atskilt fra installasjonsplanen per kategori. OEM-kataloger har ingen egen tidsbryter.\n\n" +
            "Eksempel: 6 timer — agenten ser omtrent fire ganger om dagen etter ventende WUA-oppdateringer, uavhengig av installasjonsklokken kl. 17:00."),
        ["verboseLogging"] = new(
            "Background agent diagnostics",
            "Writes extra agent activity to the local verbose log. Ordinary install steps are always logged.\n\n" +
            "Example: On — troubleshooting a missed schedule can include extra agent lines in the verbose log. Off — only ordinary install logging.",
            "Diagnostikk for bakgrunnsagent",
            "Skriver ekstra agentaktivitet til den lokale detaljloggen. Vanlige installasjonssteg logges alltid.\n\n" +
            "Eksempel: På — feilsøking av en tapt plan kan inkludere ekstra agentlinjer i detaljloggen. Av — bare vanlig installasjonslogging."),
        ["noUserWindowsUpdates"] = new(
            "Windows updates when no user is logged on",
            "Lets the Windows service install Windows updates that the saved policy already allows while nobody is logged on. Off by default. When it is off, the service still runs Defender and finishes an already confirmed restart, and it does not install Windows updates, drivers, or WinGet packages.\n\n" +
            "Example: On a server with nobody signed in, critical updates can install at the saved installation time. Drivers and applications still wait for a signed-in user.",
            "Windows-oppdateringer når ingen bruker er pålogget",
            "Lar Windows-tjenesten installere Windows-oppdateringer som den lagrede policyen allerede tillater mens ingen er pålogget. Av som standard. Når den er av, kjører tjenesten fortsatt Defender og fullfører en allerede bekreftet omstart, og den installerer ikke Windows-oppdateringer, drivere eller WinGet-pakker.\n\n" +
            "Eksempel: På en server uten pålogget bruker kan kritiske oppdateringer installeres til lagret installasjonstid. Drivere og programmer venter fortsatt på en pålogget bruker."),
        ["saveChanges"] = new(
            "Save changes",
            "Writes the policy and schedule files with what you see in the form. Existing restart permission is kept as shown.\n\n" +
            "Example: Change install time to 18:00 and press Save changes — the next scheduled run uses 18:00.",
            "Lagre endringer",
            "Skriver policy- og planfilene med det du ser i skjemaet. Eksisterende omstartstillatelse beholdes slik den står.\n\n" +
            "Eksempel: Endre installasjonstid til 18:00 og trykk Lagre endringer — neste planlagte kjøring bruker 18:00."),
        ["cancelChanges"] = new(
            "Cancel changes",
            "Reloads the form from the saved files and discards unsaved edits.\n\n" +
            "Example: You typed 12:00 by mistake, press Cancel changes — the form returns to the last saved 17:00.",
            "Avbryt endringer",
            "Laster skjemaet på nytt fra lagrede filer og forkaster ulagrede endringer.\n\n" +
            "Eksempel: Du skrev 12:00 ved en feil, trykk Avbryt endringer — skjemaet går tilbake til sist lagrede 17:00."),
        ["restoreDefaults"] = new(
            "Restore defaults",
            "Shows the default settings in the form only. Nothing is saved until you press Save changes.\n\n" +
            "Example: Press Restore defaults, review the draft, then Save changes — or Cancel changes to keep the previous saved values.",
            "Tilbakestill til standard",
            "Viser standardinnstillingene bare i skjemaet. Ingenting lagres før du trykker Lagre endringer.\n\n" +
            "Eksempel: Trykk Tilbakestill til standard, se over utkastet, og trykk Lagre endringer — eller Avbryt endringer for å beholde tidligere lagrede verdier."),
        ["updateUntilCurrent"] = new(
            "Complete Windows Update",
            "Runs rounds of Windows updates until the PC is current or the cycle stops. Drivers, firmware and feature updates stay outside this loop. Restart still follows the restart policy.\n\n" +
            "Example: Start update cycle — round 1 installs quality updates; if more remain, round 2 continues. A BIOS update is not included in this loop.",
            "Fullstendig Windows-oppdatering",
            "Kjører runder med Windows-oppdateringer til PC-en er ajour eller syklusen stopper. Drivere, fastvare og funksjonsoppdateringer står utenfor denne løkken. Omstart følger fortsatt omstartspolicyen.\n\n" +
            "Eksempel: Start oppdateringssyklus — runde 1 installerer kvalitetsoppdateringer; hvis mer gjenstår, fortsetter runde 2. En BIOS-oppdatering inngår ikke i denne løkken.")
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
