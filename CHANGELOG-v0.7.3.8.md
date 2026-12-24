# Update Express 0.7.3.8

## Dump tip

- Base: 0.7.3.7 channel (`a91e297`) on `main`
- PR #262: Seven honesty and safety improvements (`6e3da9e`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.7. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.7** and **0.7.3.6** as the published rollbacks until 0.7.3.8 is released.
