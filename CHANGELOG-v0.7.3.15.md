# Update Express 0.7.3.15

## Dump tip

- Base: 0.7.3.14 channel (`0ef4214`) on `main`
- PR #270: Health check keeps the overview BIOS serial in the UEHR1 QR (`48818b4`)
- PR #271: Installation Manager explains a Microsoft Store source failure and retries community winget packages with `--source winget` (`2a8d0fc`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.14. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.14** and **0.7.3.13** as the published rollbacks until 0.7.3.15 is released.
