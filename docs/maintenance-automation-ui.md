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

## Notifications

Older `schedule.json` files have no notice flags. Missing flags stay on, so current notices continue, including when the main window is closed. Scheduled maintenance follows the existing reminder switch. Turning a notice off hides that balloon. The test notification still opens the reminder dialog.

## Protection

Hardware compatibility stays on. The page cannot disable firmware checks. Advisory monitoring can be paused. Pausing it does not hide an incompatible firmware update and does not invent a clean bill of health.

## Not migrated

OEM catalogs have no separate timer. A failed check waits for the next interval of that category. The application has one light appearance, and this page uses those colors.
