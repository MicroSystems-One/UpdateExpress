# Update Express 0.7.2.66

## Dump tip (dbpu)

- Base: 0.7.2.65 (`20c9037`) plus main through #176 (`552eed8`: driver install shows the Windows Update HRESULT, Security Support copy icon)
- Server feature-update rows are labeled Windows Server, not Windows 10
- History stays usable when one Windows Update record cannot be read (0x80240FFF)
- HTTP 403 / 0x80244018 is explained as a refused download, so setup is not expected to start
- Deep fix can continue RestoreHealth from a Windows image (`sources\install.esd`) when the online repair fails
- History can be cleared down to successful installs. Windows' own history is left unchanged
- Large downloads show transferred size, a filling bar, and a running timer

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Critical: `latest.json` sha256 must match the published EXE asset byte-for-byte.
- Keep **0.7.2.65** release assets available for rollback.
