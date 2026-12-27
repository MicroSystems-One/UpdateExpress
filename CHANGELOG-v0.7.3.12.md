# Update Express 0.7.3.12

## Dump tip

- Base: 0.7.3.11 channel (`763d92f`) on `main`
- PR #267: Place **Vis QR-kode** / **Skjul QR-kode** on the top action row, immediately left of **Oppdater status** (`3a50975`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.11. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.11** and **0.7.3.10** as the published rollbacks until 0.7.3.12 is released.
