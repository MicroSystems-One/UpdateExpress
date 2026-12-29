# Update Express 0.7.3.16

## Dump tip

- Base: 0.7.3.15 channel (`779c2f2`) on `main`
- PR #272: Updates-page identity QR and PDF chapter pagination (`9378385`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.15. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.15** and **0.7.3.14** as the published rollbacks until 0.7.3.16 is released.
