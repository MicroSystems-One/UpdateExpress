# Update Express 0.7.2.95

## Dump tip

- Base: 0.7.2.94 channel (`618b6b7`) on `main`
- PR #217: Show plain retry wording when the update search fails (`dc8b501`)
- PR #218: Clear failed maintenance after a later newer Defender signature install (`17b4ff0`)
- PR #219: Move Defender, firewall, and connectivity status into the left menu (`64d955f`)
- PR #220: Move driver filters and history reset into the gear menu (`26fe755`)
- PR #221: Match Settings and Proxy pages to the shell, and widen tool frames (`8009dfe`)
- PR #222: Remove the thin frames around the five Vedlikehold sections (`87f7241`)
- PR #223: Remove repeated titles from Tools pages (`932c533`, resolved `2ffd6d3`)
- PR #224: Remove Settings and Proxy from the tray menu and localize remaining items (`fdf0cec`)
- PR #225: Use Windows Update Express in notice messages (`854ec19`)

## Build notes

- Authenticode dry-run (no `UE_SIGN_MODE`).
- Channel `latest.json` is unchanged until the update step.
- Keep **0.7.2.94** as the published rollback until 0.7.2.95 is released.
