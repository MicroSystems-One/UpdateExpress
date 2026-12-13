# Update Express 0.7.2.68

## Dump tip (dbpu)

- Base: 0.7.2.67 channel (`228bec9`) on `cursor/dbpu-server-history-progress-07266`
- Search results heading is blue. Last scheduled maintenance and the next planned automatic update are on the next line
- A WinGet upgrade that is already installed for all users is named as such (MSI 1603) and retried with administrator rights and machine scope

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.67** as the published rollback until 0.7.2.68 is released.
