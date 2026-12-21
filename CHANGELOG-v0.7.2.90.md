# Update Express 0.7.2.90

## Dump tip

- Base: 0.7.2.89 channel (`3e6661a`) on `main`
- PR #206: Show a recorded KB number in the failed-maintenance explanation (`688f852`)
- PR #207: Keep status-section clicks from closing the app and log unexpected exits (`edf954d`)
- PR #208: Start with the left navigation menu collapsed (`5e5acbe`)
- PR #209: Clear failed last maintenance when History later shows those updates installed (`a41a75e`)
- PR #210: Explain abbreviations on the Update Express overview (`4a809ff`)
- PR #211: See a newly published latest.json without waiting for the branch CDN cache (`e80e10a`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.89** as the published rollback until 0.7.2.90 is released.
