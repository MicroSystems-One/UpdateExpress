# Update Express 0.7.3.11

## Dump tip

- Base: 0.7.3.10 channel (`6d7a254`) on `main`
- PR #265: Keep the in-app health-report QR closed until **Vis QR-kode** is pressed (`11d2af8`)
- PR #266: Include `serialNumber` in the health-report QR payload when identifying information is on (`626ba2b`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.10. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.10** and **0.7.3.9** as the published rollbacks until 0.7.3.11 is released.
