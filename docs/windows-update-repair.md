# Windows Update repair levels

Windows Update fix has three levels. They are not the same steps.

## Quick

Disk space check, start Windows Update services, trigger detection, and scan for updates.

Quick does **not** run SFC, and it does **not** rename `SoftwareDistribution` or `catroot2`. Windows' own update history stays in place.

## Medium

Disk space check, `SFC /scannow`, save history in Update Express, stop update services, rename `SoftwareDistribution` and `catroot2` to backup names, start the services, trigger detection, and scan.

Before Medium or Deep starts, the confirmation dialog warns in Norwegian and English that those folders will be renamed. Windows' own history list is empty afterwards. Update Express still shows the saved events.

## Deep

Medium, including the folder rename, then `DISM /RestoreHealth`. If the first SFC could not repair every file, SFC runs once more after DISM.

The Problem PC pipeline still uses Medium when the deep check has warnings, and Deep when it has failures.
