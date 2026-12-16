# Update Express 0.7.2.74

## Dump tip (dbpu)

- Base: 0.7.2.73 channel (`d6e77c1`) on `cursor/dbpu-server-history-progress-07266`
- NetworkSpeedWindow redesign (PR #177): dark cyan/green nonlinear 0–1000 Mbps live gauge
- Real timed Cloudflare download (~10 s) then upload (~10 s)
- Final results: download + upload cards, ping idle / down / up, activity ratings
- Window pre-sized so results fit without scrolling

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.73** as the published rollback until 0.7.2.74 is released.
