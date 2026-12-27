# Update Express 0.7.3.14

## Dump tip

- Base: 0.7.3.13 channel (`79be554`) on `main`
- PR #269: Make the health-report QR smaller on screen (`ebd2e1a`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.13. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.13** and **0.7.3.12** as the published rollbacks until 0.7.3.14 is released.
