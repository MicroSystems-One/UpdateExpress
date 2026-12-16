# Update Express 0.7.2.75

## Dump tip (speedtest-403-fix)

- Base: 0.7.2.74 channel (`5c041dc`) on `cursor/speedtest-403-fix-a765`
- PR #178: fix Cloudflare speedtest `403 Forbidden` (browser UA + Origin/Referer; Hetzner/OVH download fallbacks)
- Restore multi-color Mbps arc bands (dark red → dark green) on the nonlinear dial
- Keep live needle/readout through both ~10 s download and ~10 s upload

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.74** as the published rollback until 0.7.2.75 is released.
