# Update Express 0.7.2.77

## Dump tip (disk health + Update health toolbar)

- Base: 0.7.2.76 channel (`3909bf0`) on `main` tip `6d602d15`
- PR #180: Update health toolbar actions / interval box aligned to `RowButton` height (27px)
- PR #181: Harddrive health shows single-disk PCs (PowerShell `ConvertTo-Json` object vs array)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.76** as the published rollback until 0.7.2.77 is released.
