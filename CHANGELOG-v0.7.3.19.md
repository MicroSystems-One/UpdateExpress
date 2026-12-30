# Update Express 0.7.3.19

## Dump tip

- Base: 0.7.3.18 channel (`bb887be`) on `main`
- PR #279: installer and setup windows at 16px corners, square application window, closed menu groups with aligned arrows, Defender and Firewall centered on the title bar, and application scans that also check Chocolatey, Scoop, and npm (`f5b17a2` plus this version bump)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.18. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.18** and **0.7.3.17** as the published rollbacks until 0.7.3.19 is released.
