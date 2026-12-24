# Update Health Protection

Update Health Protection (UHP) watches for published Windows update problems and compares them with this PC. Hardware Compatibility Protection (HCP) still decides whether a package applies to the installed hardware and software. UHP decides whether Microsoft has documented a problem for a package that does apply.

A green shield means the checks that were actually run succeeded. It does not mean the update is guaranteed to be free of defects. When the issue list cannot be retrieved, the verification column says **Ikke kontrollert**. That is not the same as “no known issues”.

## Feasibility

Windows Release Health on Microsoft Learn is the public documentation customers are told to read. It is HTML, and Microsoft does not offer a supported machine-readable feed of those pages for a desktop app. Turning that HTML into advisories would invent structure and could pick up command text. UHP therefore only checks that the documentation URL answers, and it creates no issues from the page body.

The machine-readable known-issue API is Microsoft Graph, under `/beta/admin/windows/updates/`. Microsoft documents that beta APIs are not supported for production. Calling it needs a work or school account, the WindowsUpdates permission, and an Intune Administrator or Windows Update Deployment Administrator. Personal Microsoft accounts are not supported. The desktop application does not contain a client secret or an application password. An administrator can supply a bearer token in a local file if they choose to try the beta API. Without that token the Graph provider stays off.

The Microsoft Security Update Guide and the Microsoft Update Catalog describe vulnerabilities and packages. They are not the Windows release-health known-issue list. UHP does not treat a CVE row as a reason to hold a security update.

Normal Windows Update scanning and installation do not call Graph and do not require a cloud token.

## What the PC stores

The advisory model keeps Microsoft fields and local conclusions apart. A replacement KB is recorded only when the payload contains one. Severity shown in the grid is Microsoft’s severity when the payload has it. The local risk used for the temporary hold is inferred from documented phrases such as blue screen, startup failure, or data corruption, and it is not labeled as a Microsoft rating.

A KB number by itself does not mark the PC affected. The Windows version or build documented on the advisory must match, and any documented hardware or software condition must match a present device. A KB that exists only in history, or that servicing marks as superseded, is not treated as installed.

Servicing state comes from the current Windows build and Component Based Servicing package state. `Get-HotFix` is not the source.

## Hold, repair, and removal

A confirmed severe issue can be left out of unattended installation for seven days, or until an administrator chooses to install it. The update stays in the list. The hold ends after seven days so a security update is not blocked indefinitely. If advisory data is missing or stale, installation is not blocked, and the status says the data is unavailable.

The fix button does not download a URL from the advisory. Automatic installation of a resolving package is refused until a reviewed handler has a signature result. The button explains that, and selects the row only when that KB is already in the Windows Update list.

Known Issue Rollback and other mitigations open the Microsoft article. Commands found in advisory text are not executed. Removal is offered only when the advisory explicitly says removal is supported, the package is still active and removable, a resolving update is not documented, restart is not pending, and an administrator confirms it. Removal is never unattended. The warning states that removing a cumulative security update can remove other fixes in the same package. The actual removal starts `wusa` without `/quiet`, so Windows shows its own confirmation.

## Interface

The health check header keeps Internet, Microsoft TCP, WUA, and Proxy, and adds HCP and UHP. UHP shows OK, a notice count, Tiltak nødvendig, or Ikke tilgjengelig.

The Oppdateringshelse tab sits after Historikk. It lists applicable and possible issues, the last successful check, and the source state. Actions that are not supported stay disabled.

The tray agent shows a notice when an advisory identity or its local result changes, and when advisory data is stale or unavailable. The same notice is not repeated. Utsett varsel quiets that advisory for 24 hours.

Counts are included in the existing RMM status file. The advisory text is not copied there. The status file does not add a serial number. A local `uhp-audit.jsonl` records decisions. A Windows Event Log source is not registered, because that would change the machine for every user.

The refresh interval defaults to 60 minutes and can be changed on the health tab (15 to 1440 minutes). Failed checks back off. A check is not repeated more often than the interval unless the user presses Sjekk på nytt.

## Limitations

- Without the optional Graph beta token or an administrator-supplied `uhp-advisories.json`, UHP has no issue records. The status is unchecked / unknown (`Ikke tilgjengelig`, left menu `Ukjent` / `Unknown`). Zero applicable issues in that state is not a clean health result. The release-health site being online is not treated as an empty issue list. A cached issue list is ignored when neither source is present.
- Graph beta can change or omit KB numbers. Missing KB numbers keep the match at “unable to determine” or “not affected” rather than a guessed KB.
- Package signature and package integrity are still not inspected by Update Express before a download. The verification tooltip says the signature was not checked.
- `wusa` removal depends on Windows accepting the package. A permanent servicing package is not forced out.
- The app has one light appearance. UHP uses the same type, colors, and header lamps.
- Two processes (the window and the tray) each keep their own refresh timer. They share the cache file.
