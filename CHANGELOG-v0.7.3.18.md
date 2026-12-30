# Update Express 0.7.3.18

## Dump tip

- Base: 0.7.3.17 channel (`8eeea2a`) on `main`
- PR #274: labeled left navigation, Debloat, restyled setup wizard, Defender and Firewall in the header, connectivity status on Settings, rounded setup and main windows, maximized windows kept in the work area, Maintenance clocks kept on the saved times (`1b30aa4`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`). Published unsigned, same as 0.7.3.17. No code-signing certificate was available.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.17** and **0.7.3.16** as the published rollbacks until 0.7.3.18 is released.
