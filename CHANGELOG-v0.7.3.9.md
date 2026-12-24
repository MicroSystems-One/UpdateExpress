# Update Express 0.7.3.9

## Dump tip

- Base: 0.7.3.8 channel (`ccb9dfe`) on `main`
- PR #263: Unattended install script, no-user Windows updates, tray language, and OEM signature gate (`57355fa`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.8. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.8** and **0.7.3.7** as the published rollbacks until 0.7.3.9 is released.
