# Update Express 0.7.3.17

## Dump tip

- Base: 0.7.3.16 channel (`f683b0a`) on `main`
- PR #273: SMBIOS UUID serial fallback on virtual machines with no firmware serial (`862ffaf`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.16. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.16** and **0.7.3.15** as the published rollbacks until 0.7.3.17 is released.
