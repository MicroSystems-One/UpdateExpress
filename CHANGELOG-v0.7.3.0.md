# Update Express 0.7.3.0

## Dump tip

- Base: 0.7.2.99 channel (`61fa9c2`) on `main`
- PR #238: Move OS status onto the Updates title row (`47efe71`)
- PR #239: Move and space the left-menu status block (`6d3e0f0`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.99** as the published rollback until 0.7.3.0 is released.
