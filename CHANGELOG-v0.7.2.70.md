# Update Express 0.7.2.70

## Dump tip (dbpu)

- Base: 0.7.2.69 channel (`0c0e896`) on `cursor/dbpu-server-history-progress-07266`
- Working hours and installation time use TT:MM. Digits such as 1730 become 17:30. Fields are sized for HH:mm
- Check-interval lists on Maintenance & Automation share one short fixed width
- Notification switches sit in two centered rows (4 + 3)
- Each meaningful choice on Maintenance & Automation has a clickable information icon with a short Norwegian or English explanation

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.69** as the published rollback until 0.7.2.70 is released.
