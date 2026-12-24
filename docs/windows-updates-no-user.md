# Windows updates when no user is logged on

The Maintenance page and the installer options have the same yes/no setting, `Install Windows updates when no user is logged on` / `Installer Windows-oppdateringer når ingen bruker er pålogget`. It is off by default. The installer writes the same `InstallWindowsUpdatesWhenNoUserLoggedOn` value the Maintenance page uses.

Silent install and the generated unattended script keep the setting off unless the saved Maintenance value is already on.

When the setting is on, the Windows service may install Windows updates that the existing policy already allows while no user is logged on. The install still follows the saved category switches, installation days, and installation time.

When the setting is off, the service keeps the earlier behavior: it runs Defender and finishes an already confirmed restart, and it does not install Windows updates, drivers, or WinGet packages.

Drivers and WinGet packages stay with the signed-in user's background agent.
