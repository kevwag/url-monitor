# Release checklist

## v1.0.4 — must be completed before tagging or publishing

- [ ] **Remove the private example domain from public material.** It currently appears in `README.md` (the Full vs. Reachable example) and in `tests/UrlCheckerTests.cs` (sample targets). Replace it with a neutral example or another public URL that shows the same useful behaviour (host reachable/pingable while HTTP returns a 4xx), and keep the private URL out of this checklist, commit messages and release notes.
- [ ] Search all tracked files (including the README bundled into the installer) to confirm the private domain no longer appears anywhere publicly.
- [ ] Search the rebuilt `dist\UrlMonitor.exe` and `README.md` in the installer for the private domain as a final check.
- [ ] Add an opt-in uninstaller choice to also delete `%APPDATA%\UrlMonitor` (settings and default logs) and any custom log file recorded in the settings. Keep data by default for silent/unattended uninstalls unless an explicit switch is passed.
- [ ] Add a **Monitor → Icon Style** setting with **Enhanced** (current tick overlay) and **Basic** (no overlays) options; default **Enhanced**. It controls overlays on all statuses together (green tick, amber and red), not per-status.
- [ ] Add a **Keep icon visible in taskbar** setting, default **enabled** — including for a fresh install the user never opens, such as a silent winget install — so the tray icon is not hidden in the overflow area and users can turn it off once the app is running. Implement best-effort via the undocumented `HKCU\Control Panel\NotifyIconSettings\<id>\IsPromoted = 1` entry matching the app's executable path, without admin rights, and handle the icon entry being created after startup.
- [ ] Bump the version to 1.0.4 in app metadata, About tab, installer, log header, tests and docs.
- [ ] Rebuild the app, run all tests, rebuild the installer, and verify the uninstaller data-removal flow and both new settings with a non-elevated test build; verify taskbar promotion on this PC with the installed path.
- [ ] Publish the v1.0.4 GitHub Release with the installer and portable EXE.
- [ ] Submit/merge the winget update to 1.0.4.
- [ ] On this PC, run `winget upgrade --id Kevwag.URLMonitor --exact` while URL Monitor is running and confirm close, replace, restart and log continuation.

## Standing notes

- `WINGET_TOKEN` repository secret is configured for the automated winget update workflow (classic PAT with `public_repo` scope, expiring 2028-01-01; rotation reminder set for 2027-12-18).
- The initial Kevwag.URLMonitor winget manifest (1.0.3) is merged; once it is visible in the winget catalog, replace the manual install on this PC with the winget-managed install so the next update can be tested via `winget upgrade`.
