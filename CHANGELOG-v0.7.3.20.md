# Update Express 0.7.3.20

## Dump tip

- Base: 0.7.3.19 channel (`6a7a243`) on `main`
- PR #284: left menu starts collapsed as the icon rail, Din datamaskin under Home with live CPU, memory, and free space, Proxy settings moved from the left menu to Settings, System cleaner under Storage that scans first and cleans only after selection and confirmation, and Firefox profile junctions and symbolic links skipped during a cleaner scan (`cf70c77` plus this version bump)

## Build notes

- Authenticode dry-run unless `UE_SIGN_MODE` is set. Published unsigned, same as 0.7.3.19, unless a code-signing identity is configured.
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.3.19** and **0.7.3.18** as the published rollbacks until 0.7.3.20 is released.
