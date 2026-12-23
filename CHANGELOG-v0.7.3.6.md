# Update Express 0.7.3.6

## Dump tip

- Base: 0.7.3.5 channel (`74e09f1`) on `main`
- PR #260: Match the Helsesjekk PDF to the on-screen health report (`e0f7ca8`)
- PR #227: Show Windows Update Express as the Windows toast header (`7b439e6`)
- PR #228: Show Unknown for unavailable UHP status in the left menu (`43a6b57`)
- PR #229: Add a left-menu info icon that explains HCP and UHP (`cf9254a`)
- PR #230: Show Internet: OK and put Proxy, HCP, and UHP on separate left-menu lines (`6a05c40`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.5** and **0.7.3.4** as the published rollbacks until 0.7.3.6 is released.
