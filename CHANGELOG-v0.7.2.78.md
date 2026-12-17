# Update Express 0.7.2.78

## Dump tip (WUA default + Harddrive status + OEM progress)

- Base: 0.7.2.77 channel (`06999eb`) on `main` tip after #182–#184
- PR #182: **All WUA drivers** checked by default on new installs
- PR #183: Harddrive Health **Reading disks** status — bold, busy color, animated ellipsis
- PR #184: Visible OEM package download progress bar in Results (large Lenovo/Dell/HP EXEs)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.77** as the published rollback until 0.7.2.78 is released.
