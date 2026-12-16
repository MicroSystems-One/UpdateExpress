# Update Express 0.7.2.69

## Dump tip (dbpu)

- Base: 0.7.2.68 channel (`6f95618`) on `cursor/dbpu-server-history-progress-07266`
- Lists keep the newest driver version for each device. This PC shows installed firmware under the GPU temperature
- Hardware Compatibility Protection hides updates that do not match this computer. Firmware without a safe identity is rejected. Ordinary Windows security updates stay visible
- Update Health Protection compares Windows updates with Microsoft known-issue data when an administrator supplies a list or a Graph beta token. Without that list the status stays "not checked"
- Maintenance & Notifications is now Maintenance & Automation, with one schedule, one save, and firmware kept manual
- Complete Windows Update stays a separate action. Automatic restart is not turned on for existing installations

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.68** as the published rollback until 0.7.2.69 is released.
