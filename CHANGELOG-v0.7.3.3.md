# Update Express 0.7.3.3

## Dump tip

- Base: 0.7.3.2 channel (`9f90e02`) on `main`
- PR #244: Keep the full Helsesjekk score-ring text (`eb58c25`)
- PR #245: Align Helsesjekk result columns (`91969e5`)
- PR #246: Measurement column headers (`da943de`)
- PR #248: Response-time labels (`0b6399a`, restacked `fe57613`)
- PR #247: Move Helsesjekk recommendations into the closing summary (`d0ccd9b`, merged `80dda26`)
- PR #250: Align hard disk health and temperature with name and size (`06ba72d`)
- PR #251: Show Windows in the launcher window title (`9744868`)
- PR #252: Remove the left restart banner and pulse Omstart kreves (`94829f1`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.2** as the published rollback until 0.7.3.3 is released.
