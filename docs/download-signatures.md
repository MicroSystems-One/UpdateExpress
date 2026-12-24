# Download signatures

Update Express still publishes unsigned release EXEs until a code-signing certificate and `UE_SIGN_MODE` are configured. `tools\Sign-Release.ps1` dry-runs in that case and does not claim the build is signed.

## Self-update

`AppUpdateInstaller` downloads the channel EXE, then:

1. Checks SHA-256 against `latest.json`.
2. Checks the package version.
3. Checks Authenticode.

If the file has no Authenticode signature, the SHA-256 check still accepts today's unsigned channel, and the install log records that the file is unsigned.

If a signature is present, it must be valid and from the expected publisher identity `MicroSystems`. Matching is exact after whitespace and case normalization. A name that merely contains that token, such as `MicroSystems Consulting Ltd`, is rejected. A present signature that is invalid or from another publisher stops the self-update.

## OEM packages

`OemPackageDownload` checks Authenticode after an OEM package download. Readme text files are not treated as installers.

- Unsigned OEM packages may still be saved.
- A signature that is present must be valid and from an allowlisted publisher identity for that catalog (Lenovo, Dell, or HP), or from Microsoft / Microsoft Windows Hardware Compatibility Publisher. A signer whose name only contains `Dell` is not accepted as Dell.
- A package that fails a present signature check is deleted and is not offered for install. The same check runs again before an OEM installer is started.
