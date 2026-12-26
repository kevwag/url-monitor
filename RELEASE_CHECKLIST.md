# Release checklist

## v1.0.4 — must be completed before tagging or publishing

- [ ] **Remove the private example domain from public material.** It currently appears in `README.md` (the Full vs. Reachable example) and in `tests/UrlCheckerTests.cs` (sample targets). Replace it with a neutral example or another public URL that shows the same useful behaviour (host reachable/pingable while HTTP returns a 4xx), and keep the private URL out of this checklist, commit messages and release notes.
- [ ] Search all tracked files (including the README bundled into the installer) to confirm the private domain no longer appears anywhere publicly.
- [ ] Search the rebuilt `dist\UrlMonitor.exe` and `README.md` in the installer for the private domain as a final check.
- [ ] Add an opt-in uninstaller choice to also delete `%APPDATA%\UrlMonitor` (settings and default logs) and any custom log file recorded in the settings. Keep data by default for silent/unattended uninstalls unless an explicit switch is passed.
- [ ] Bump the version to 1.0.4 in app metadata, About tab, installer, log header, tests and docs.
- [ ] Rebuild the app, run all tests, rebuild the installer, and verify the uninstaller data-removal flow with a non-elevated test build.
- [ ] Publish the v1.0.4 GitHub Release with the installer and portable EXE.
- [ ] Submit/merge the winget update to 1.0.4.
- [ ] On this PC, run `winget upgrade --id Kevwag.URLMonitor --exact` while URL Monitor is running and confirm close, replace, restart and log continuation.

## Standing notes

- `WINGET_TOKEN` repository secret is required for the automated winget update workflow. It is not configured yet.
- v1.0.3 is installed manually on this PC from the GitHub Release installer; the next update should be performed through winget once 1.0.4 is live there.
