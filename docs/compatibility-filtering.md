# Compatibility filtering and verification

Update Express keeps an update out of the visible lists until it has passed the checks that apply to its category. The same decision is made again immediately before installation. Rejected updates are written to the activity log and are not offered, counted, selected, or queued.

Applicability and package integrity are separate. A green shield means the applicability checks for that category completed. The tooltip does not say that the digital signature or the package integrity was checked unless that inspection has actually run. Scanning an OEM catalog, matching a manufacturer name, or finishing a download does not by itself produce the shield.

## What each category must pass

- **Windows software, including security updates.** The row came from Windows Update Agent or from the local feature-update offer for this PC. The title must not demand another operating system or another processor architecture. OEM catalog fields are not required, so a Microsoft security update stays visible when those fields are empty.
- **Windows drivers.** When the present-device inventory is loaded and the update carries a hardware ID, that ID must match a device on this PC. When the inventory cannot be read, a Windows Update driver is kept and the tooltip does not claim a hardware-ID check.
- **BIOS, UEFI, and other firmware.** Fail closed. A Lenovo BIOS package is accepted only when its BIOS family matches the installed family (for example installed `M66KT` rejects `M65KT18A`). A firmware package with no BIOS family and no matching hardware ID is rejected. An unverified firmware package is not installed.
- **OEM drivers.** The catalog machine type must not be a different machine. When the device inventory is loaded, a distinctive token in the title (such as `MT7925`) must appear on a present device. A token for another chip (`MT7920`) is rejected.
- **WinGet applications.** The upgrade list is already limited to installed applications. An empty installed version is rejected. The tooltip records the version, Windows, and architecture checks, not a BIOS check and not a signature check.

Windows 10 and Windows 11 are not treated as a mismatch. Many OEM packages that apply to Windows 11 are still labeled Windows 10. Windows 7, Windows 8, and Windows XP in the title are rejected.

## Where the filter runs

- Windows Update search results, before they reach the grid, the health count, notifications, or an install queue.
- OEM catalog results, before they are merged into the driver list.
- WinGet upgrade results, before they are shown or queued.
- Restored pending results, when a saved search is loaded again.
- Install selected, install one driver, scheduled Windows installs, automatic driver installs, OEM downloads, and WinGet upgrades.

The visible counters, Select all, and the background queues use the filtered collection. History keeps the date and time column. Alle, Windows-oppdateringer, Programmer, and Drivere / fastvare show Verifisering instead. A passed row shows a green shield and **Verifisert**.

Rejected rows are appended to the activity log with the title, version, source, detected and required identifiers, the result, the reason, and the time. They are marked not visible and not permitted to install.

## Known limitations

- A WUA firmware package whose title has no BIOS family and whose hardware ID does not match a present device is hidden, even when Windows Update listed it. That includes generic titles such as "Lenovo Ltd. Firmware Driver Update".
- An OEM driver whose title does not share a token with the Windows device name is hidden while the device inventory is available. A package named for a marketing name such as "Calliope" can be hidden when Windows only reports "HID Keyboard Device".
- If the device inventory cannot be read, OEM drivers are kept when the catalog machine type matches, and Windows drivers are kept without a hardware-ID claim. Firmware still fails closed.
- Dell and HP catalog rows do not yet carry a machine type. They stay only when a title token matches a present device.
- Package signature and package integrity are not marked complete at scan time. Those lines appear only after a downloaded package has been inspected, which this version does not do.
- A queued WinGet install that did not store the installed version is refused when the title is firmware or names another OS or architecture. It is otherwise allowed because the queue was built from WinGet's installed-application upgrade list.
