# Unattended install script

Maintenance and Settings share one button, `Unattended script` / `Skript for stille installasjon`. It is not repeated on each page.

The button reads the saved `update-policy.json`, `schedule.json`, and UHP monitoring values. Unsaved Maintenance edits are not included. Settings are already saved when they change.

The window shows the generated PowerShell script. The user can copy it or save it as a `.ps1` file.

## What the script does

The script installs Update Express with the existing silent switches:

1. `--apply-maintenance install … --silent`
2. `--finalize-shortcuts … --silent`

It then writes this app's own policy and settings from the saved choices. Paths passed to `Start-Process`, including the installer path and the elevation relaunch, are quoted so a folder name with spaces stays one argument.

## Installer defaults

Installation scope, shortcuts, and the Windows service are not on the Maintenance or Settings pages. The script uses the installer's current defaults and the window says so:

- all users
- desktop shortcut, Start menu, and taskbar pin
- background agent
- Windows service

## What the script does not change

The script may install the app and write the app's own policy and settings. It does not change Windows Update policy, the system proxy, or Windows security settings. It does not stop N-able PME.

## Windows Server

On Windows Server the script does not turn automatic restart on unless the saved Maintenance choice already says so. The window warns about that choice.

Silent install and this script keep `Install Windows updates when no user is logged on` off unless the saved Maintenance value is already on.
