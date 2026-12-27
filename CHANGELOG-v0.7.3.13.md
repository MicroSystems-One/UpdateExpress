# Update Express 0.7.3.13

## Dump tip

- Base: 0.7.3.12 channel (`948b876`) on `main`
- PR #268: Add identity and measured values to the health-report QR (`4e28b56`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.12. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.12** and **0.7.3.11** as the published rollbacks until 0.7.3.13 is released.
