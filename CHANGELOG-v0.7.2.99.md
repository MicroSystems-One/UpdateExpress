# Update Express 0.7.2.99

## Dump tip

- Base: 0.7.2.98 channel (`5634bf7`) on `main`
- PR #233: Stack left-menu connection status items on separate lines (`6b86fa4`)
- PR #234: Ask before every health-check internet test (`39ee9f4`)
- PR #235: Show activity score and grade in separate colored columns (`6f74e93`)
- PR #236: Add a brief health summary at the bottom of Helsesjekk status (`ed21ec0`, resolved `640e2f8`)
- PR #237: Add optional machine tag Merk / Tags (`efcf69a`, resolved `15937bc`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.98** as the published rollback until 0.7.2.99 is released.
