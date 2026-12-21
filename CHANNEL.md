# Update Express channel

Public self-update channel lives on this repository.

The published channel file is:

`https://raw.githubusercontent.com/MicroSystems-One/UpdateExpress/main/latest.json`

That branch URL is served with a five-minute CDN cache. Clients resolve the current `main` commit first, then read `latest.json` at that commit SHA so a newly published channel file is visible without waiting for the branch cache.

Release EXE assets: GitHub Releases on `MicroSystems-One/UpdateExpress`.

Former channel repo `UpdateExpress-Releases` is superseded.
