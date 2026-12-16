# Update Express 0.7.2.73

## Dump tip (dbpu)

- Base: 0.7.2.72 channel (`a3f1a13`) on `cursor/dbpu-server-history-progress-07266`
- WinGet MSI all-users upgrades retry with `--custom ALLUSERS=1` (no uninstall required); Norwegian `Feilet` rows stay failed on rescan
- Maintenance Save / Cancel / Restore buttons centered with distinct colors (Save green)
- Fix Update tools icon moved onto the Complete Windows Update card header (tooltip only)
- Internet speedtest icon + window (ping, HTTP latency, Cloudflare download Mbps, color-banded gauge)
- Harddrive health icon + CrystalDiskInfo-inspired window (Windows PhysicalDisk health / SMART summary)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.72** as the published rollback until 0.7.2.73 is released.
