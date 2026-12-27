# Update Express 0.7.3.10

## Dump tip

- Base: 0.7.3.9 channel (`b8bacbd`) on `main`
- PR #264: Add a QR code to the finished health report (`898d02c`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.9. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.9** and **0.7.3.8** as the published rollbacks until 0.7.3.10 is released.
