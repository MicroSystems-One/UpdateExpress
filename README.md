# Update Express

Windows update management application for MicroSystems technicians and MSPs.

**Current version:** 0.7.3.19  

**Platform:** Windows 10/11 x64  
**Stack:** .NET 10 / WPF / C#  
**GitHub home:** https://github.com/MicroSystems-One/UpdateExpress

## Build

Requirements: .NET 10 SDK on Windows.

```bat
BYGG-EXE.cmd
```

Output: `Publisert\UpdateExpress_v0.7.3.19.exe`

After publish, `BYGG-EXE.cmd` calls `tools\Sign-Release.ps1`. Until a code-signing identity is configured, that step **dry-runs** (exit 0) and leaves the EXE unsigned. To enable signing later, set `UE_SIGN_MODE=azure` or `signtool` plus the documented env vars (no secrets in git). Sample Azure metadata: `tools\azure-signing.metadata.sample.json`.

Self-update still accepts today's unsigned channel after the SHA-256 check, and records that the file is unsigned. If a downloaded Update Express package has an Authenticode signature, that signature must be valid and from the expected publisher. An OEM package is offered only when it has a valid Authenticode signature from the expected publisher. An unsigned OEM package is rejected and is not offered for install. See [`docs/download-signatures.md`](docs/download-signatures.md).

Unattended install from the saved Maintenance and Settings choices: [`docs/unattended-install-script.md`](docs/unattended-install-script.md). Windows updates while no user is logged on: [`docs/windows-updates-no-user.md`](docs/windows-updates-no-user.md).

## Update channel

The published channel file is:

`https://raw.githubusercontent.com/MicroSystems-One/UpdateExpress/main/latest.json`

Clients resolve the current `main` commit and read `latest.json` at that SHA. The branch URL above can stay cached for five minutes after a channel publish.

Release EXE assets are published as GitHub Releases on this same repository.

## Notes

- Do not commit published EXE binaries or `bin/` / `obj/` folders.
- See versioned `CHANGELOG-v*.md` files for release history.
- Microsoft App Control / WDAC and self-update: see [`docs/app-control-updateexpress.md`](docs/app-control-updateexpress.md).
- Download signatures: [`docs/download-signatures.md`](docs/download-signatures.md).
- Proxy connection test: [`docs/proxy-connection-test.md`](docs/proxy-connection-test.md).
- Windows Update repair levels: [`docs/windows-update-repair.md`](docs/windows-update-repair.md).
- Optional updates: [`docs/optional-updates.md`](docs/optional-updates.md).
- History PDF: [`docs/history-pdf.md`](docs/history-pdf.md).
- PC identity QR: [`docs/identity-qr.md`](docs/identity-qr.md).
- Health report QR: [`docs/health-qr.md`](docs/health-qr.md).
- Unattended install script: [`docs/unattended-install-script.md`](docs/unattended-install-script.md).
- Windows updates when no user is logged on: [`docs/windows-updates-no-user.md`](docs/windows-updates-no-user.md).
