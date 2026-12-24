# Maintenance and automation

The maintenance page is one form. It writes the same policy and schedule files as before.

## What moved

| Former control | Now |
| --- | --- |
| Install days, install time, reminders | Maintenance schedule, and the scheduled-maintenance notice |
| Active hours and reboot countdown | Working hours live only on the schedule. Restart policy uses them. |
| Defender, critical and general minute boxes | Check-interval lists. The values are still minutes in `update-policy.json`. |
| Separate preferred times | One installation clock |
| Application, driver and Windows hour boxes | Driver and application checks are on those rows. Windows discovery stays under Advanced. |
| Save Schedule and Save Policy | Save changes writes both. Cancel reloads the files. |
| Update until current | Its own action, Fullstendig Windows-oppdatering / Complete Windows Update |

Firmware stays manual. The firmware switch is disabled, and saving still forces `AutomaticFirmware` to false.

## Discovery and installation

A check interval decides when the agent looks. The installation clock and weekdays decide when critical, general, driver and application installs are offered. Defender signatures still install on their own check interval.

## Working hours

If the installation time falls inside the working hours, Save changes asks for the explicit permission. An existing schedule that already installs inside those hours shows the permission on, so opening the page and saving does not move the clock. The permission is `AllowInstallDuringActiveHours`. Older policy files simply omit it.

## Restart

Existing installations keep the saved reboot mode. Restore defaults and the healthcare profile show automatic restart off, and nothing is written until Save changes. The healthcare profile also turns driver and application automation off in the form only.

Profiles fill the form. They do not save and they do not start an installation.

## Windows updates when no user is logged on

`Install Windows updates when no user is logged on` is a yes/no choice on this page and on the installer options. It is off by default. Both write the same saved policy value. When it is on, the Windows service may install Windows updates that the saved policy already allows while nobody is logged on. When it is off, the service keeps the earlier behavior: it runs Defender and finishes an already confirmed restart, and it does not install Windows updates, drivers, or WinGet packages. Drivers and WinGet packages stay with the signed-in user's background agent. The service checks the saved choice and the logged-on session again immediately before an unattended install and before an unattended restart. A restart deferred until outside active hours can be finished by the service after those hours while the choice is still on and nobody is logged on.

## Unattended install script

One shared button, `Unattended script`, appears on Maintenance and Settings. It reads the saved Maintenance and Settings files and opens a window with a PowerShell script. Unsaved Maintenance edits are not included. The script uses `--apply-maintenance` with `--silent`, then `--finalize-shortcuts`. See [`unattended-install-script.md`](unattended-install-script.md).

## Notifications

Older `schedule.json` files have no notice flags. Missing flags stay on, so current notices continue, including when the main window is closed. Scheduled maintenance follows the existing reminder switch. Turning a notice off hides that balloon. The tray balloon for new updates follows the language choice and the Available updates notice setting, the same way other balloons go through that filter. The test notification still opens the reminder dialog.

## Protection

Hardware compatibility stays on. The page cannot disable firmware checks. Advisory monitoring can be paused. Pausing it does not hide an incompatible firmware update and does not invent a clean bill of health.

## Not migrated

OEM catalogs have no separate timer. A failed check waits for the next interval of that category. The application has one light appearance, and this page uses those colors.
