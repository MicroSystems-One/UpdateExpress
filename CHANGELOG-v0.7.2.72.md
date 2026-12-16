# Update Express 0.7.2.72

## Dump tip (dbpu)

- Base: 0.7.2.71 channel (`392c432`) on `cursor/dbpu-server-history-progress-07266`
- Search-results heading: «Neste installasjonsvindu (plan)» / “Next install window (schedule)” instead of the old automatic-update wording
- Heading also shows «Planlagt omstart» / “Planned restart” when a reboot is armed
- Tooltip clarifies that postponing a restart does not move the install window, and that updates without reboot use only the install window
- Restart notice postpone is 30 minutes (button, delay, and related strings)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.71** as the published rollback until 0.7.2.72 is released.
