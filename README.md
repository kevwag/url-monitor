# URL Monitor

A small Windows system-tray application that watches one URL (or IP address) and shows its status at a glance. Current version: **v1.0.3**.

| Tray icon | Status | What it means |
| --- | --- | --- |
| Green disc with a check mark | **Online** | **Full:** the URL answered with HTTP 200–399.<br>**Reachable:** the host/IP answered a ping, or the URL answered with any HTTP status. |
| Amber disc with an exclamation mark | **Offline** | **Full:** the URL answered with HTTP 400–599, or gave no response at all while internet connectivity probes succeeded.<br>**Reachable:** neither ping nor any HTTP response succeeded, while internet connectivity probes succeeded. |
| Blinking red disc with a cross | **No internet connection** | No response arrived, and Windows reports no usable network interface or both connectivity probes failed. The icon alternates between bright and dim red every 500 ms. |
| Grey disc with three dots | **Checking...** | Transient state on startup or immediately after changing the target. Periodic re-checks keep showing the previous status until the new result arrives. |

### Full vs. Reachable

- **Full** checks the complete URL. It adds `https://` when no scheme is given, follows redirects, and requires a healthy HTTP response (200–399). A 404 or 500 counts as **Offline**.
- **Reachable** checks whether the target can be reached at all. It pings the host/IP and requests the URL at the same time; a ping reply or **any** HTTP response (even 403, 404 or 500) counts as **Online**.

For example, `http://firelive.org/` answers `404 Not Found` from nginx even though the host is up and pingable: it is **Offline** in Full mode but **Online** in Reachable mode. Settings saved by v1.0.0 are migrated to Reachable automatically, so an existing target stays green after upgrading.

## Install

Run **`dist\URLMonitor-Setup-1.0.3.exe`** (about 2.1 MB) and follow the wizard. The installer:

- Installs URL Monitor into its own folder: `C:\Program Files\URL Monitor`
- Adds **URL Monitor** to the Start Menu (and optionally the desktop)
- Sets URL Monitor to run automatically when you sign in
- Registers the app in **Settings > Apps > Installed apps** with an uninstaller
- Offers to launch URL Monitor on the Finish page of a fresh interactive install
- **Handles an already-running instance automatically:** setup stops any running `UrlMonitor.exe` just before copying the new files and, if it was running beforehand, starts the new version again after installation. This works for silent/unattended updates too (winget, UniGetUI, etc.), so monitoring and logging resume after a short pause with no prompts and no manual exit step.
- Stops a running copy during uninstall as well, without restarting it

A fresh silent install does not launch the app immediately; the startup entry runs it at the next sign-in. A silent update of an app that was already running restarts it immediately.

The installer requests administrator rights (UAC) because it writes to `C:\Program Files` and the machine-wide startup registry key. It is not code-signed, so Windows SmartScreen may show a warning for a new release; choose **More info > Run anyway** if you trust the download.

**Upgrading from v1.0.0, v1.0.1 or v1.0.2:** just run the newer setup. You do not need to exit the tray app first — any running copy is stopped, replaced and restarted automatically. Your `%APPDATA%\UrlMonitor\settings.txt` is kept. Settings written by v1.0.0 (URL only) are converted to the new format and switched to Reachable mode on first launch.

**Uninstall:** use **Settings > Apps > Installed apps > URL Monitor > Uninstall** (or the Start Menu uninstall shortcut). This closes a running copy and removes the program folder, shortcuts and the startup entry. Your settings and logs in `%APPDATA%\UrlMonitor` — and any custom log file location — are left in place; delete them manually if you want a clean removal.

`dist\UrlMonitor.exe` can also be run directly without installing; it uses the same settings location and single-instance mutex as the installed copy.

## winget

A manifest for **`Kevwag.URLMonitor`** has been submitted to the Windows Package Manager Community Repository (`microsoft/winget-pkgs`). Once it is accepted, you can install and upgrade with:

```powershell
winget install --id Kevwag.URLMonitor --exact
winget upgrade --id Kevwag.URLMonitor --exact
```

The installer is designed for unattended upgrades: if URL Monitor is running when winget (or a tool such as UniGetUI) starts the update, setup closes it, installs the new files and launches the new version again automatically.

Future GitHub Releases are submitted to winget automatically by `.github/workflows/winget-release.yml`. The workflow runs when a release is published, downloads `URLMonitor-Setup-<version>.exe`, and calls `wingetcreate update Kevwag.URLMonitor --version <version> --urls <installer-url> --submit`. It needs a repository secret named **`WINGET_TOKEN`** containing a classic GitHub personal access token with `public_repo` scope (able to fork and open pull requests in `microsoft/winget-pkgs`). Add it under **Settings > Secrets and variables > Actions > New repository secret**. Until the initial manifest is merged the workflow skips automatically; after that, a missing secret causes the workflow to fail with a clear message. The workflow can also be run manually from the **Actions** tab (**Update winget manifest > Run workflow**) by entering a release tag such as `v1.0.4`. As with any winget package, an update becomes available to users once the manifest PR is reviewed and merged, after which `winget upgrade` picks it up.

## Use

On first launch, the settings panel opens with default values. If you cancel it, the defaults (`www.google.com`, Full, logging off) are kept and remembered. The default settings live in `%APPDATA%\UrlMonitor\settings.txt`.

- **Right-click** the tray icon for two options:
  - **Settings...** opens the tabbed settings panel.
  - **Exit** removes the icon, stops monitoring and quits.
- **Left-click** the icon for a balloon with the target, monitoring type and the time of the last check.
- Hover over the icon for the status and target in a tooltip.
- Only one instance runs at a time.

On Windows 11, new tray icons often start in the hidden overflow area. Click the `^` chevron near the clock and drag the icon onto the taskbar, or enable it under **Settings > Personalization > Taskbar > Other system tray icons**.

### Settings panel

**Monitor tab**

- **URL or IP address** — default text is `www.google.com`. Accepts host names, full `http://`/`https://` URLs, IPv4 addresses and IPv6 addresses. A missing scheme is assumed to be `https://`.
- **Monitoring type** — **Full** (full URL must return HTTP 200–399) or **Reachable** (ping reply or any HTTP response from the host/URL).

**Logging tab**

- An on/off **Enable logging** toggle (off by default).
- **Log file location** text box with a **Browse...** button that opens a save-file browser. The default is `%APPDATA%\UrlMonitor\url-monitor.log`; missing folders are created automatically when logging is enabled.
- A **Change State / Verbose** toggle:
  - **Change State** (default) records only transitions, such as `Online -> Offline`, `Offline -> No internet connection`, or recovery back to `Online`. The first result after startup (or after changing the target) becomes the baseline and is not written as a change. If logging is switched on while a status is already known, that status becomes the baseline.
  - **Verbose** records every completed check with its status, detail and duration.

Each time logging starts (or its settings are saved), a session header is appended to the file. Log entries are also appended; existing entries are never overwritten.

```text
2026-12-25 14:58:23 ===== URL Monitor v1.0.3 | Full: http://127.0.0.1:18080/status | Logging: Change State =====
2026-12-25 14:58:38 [State change] Online -> Offline (HTTP 404) | http://127.0.0.1:18080/status | Full
2026-12-25 14:58:53 [State change] Offline -> Online (HTTP 200) | http://127.0.0.1:18080/status | Full
```

```text
2026-12-25 14:56:41 ===== URL Monitor v1.0.3 | Full: https://www.google.com/ | Logging: Verbose =====
2026-12-25 14:56:42 [Check] Online (HTTP 200, 756 ms) | https://www.google.com/ | Full
```

If the log file cannot be opened or written, URL Monitor shows a tray balloon and stops logging rather than interrupting monitoring. Open Settings and click OK to try again.

**About tab**

Shows four separate lines:

```text
URL Monitor
v1.0.3
By Kevwag
https://kevwag.github.io
```

## How the status is decided

- Checks run on startup, immediately after changing the target or monitoring type, and then every 15 seconds after the previous check finishes.
- A check sends an HTTP `GET` request, reads only the response headers (the page body is not downloaded), follows up to 10 redirects, and times out after 10 seconds.
- **Full mode:** HTTP 200–399 is Online; any other HTTP response is Offline immediately (the server answered, so internet connectivity exists).
- **Reachable mode:** a ping (5 second timeout) and an HTTP request run together. A ping reply or any HTTP response is Online. For bare IP addresses the HTTP request targets `https://<ip>/`; for a full URL its own address is used.
- When neither succeeds, the app checks whether a network interface is available and probes two independent endpoints concurrently (5 second timeout each):
  - `http://www.msftconnecttest.com/connecttest.txt`
  - `https://www.cloudflare.com/cdn-cgi/trace`
- If the interface is unavailable or both probes fail, the status is **No internet connection** (blinking red). If at least one probe gets any HTTP response, internet works and the problem is the target itself, so the status is **Offline** (amber).

The EXE has an embedded icon and draws the tray icons in code, so there are no runtime dependencies beyond .NET Framework 4.8. It uses the system proxy settings and enables TLS 1.0/1.1/1.2 (TLS 1.2 is used whenever the server supports it).

## Build and test

No SDK, IDE or NuGet packages are needed: the build uses the C# compiler that ships with .NET Framework 4.x. Building the installer additionally uses Inno Setup 6; `build-installer.ps1` downloads the pinned official Inno Setup 6.7.4 release into `tools\InnoSetup` (ignored by git) if `ISCC.exe` is not already installed.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1            # -> dist\UrlMonitor.exe
powershell -ExecutionPolicy Bypass -File .\test.ps1             # runs the automated tests
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1  # builds the app and -> dist\URLMonitor-Setup-1.0.3.exe
```

- `build.ps1` compiles `src\*.cs` with `csc.exe` into `dist\UrlMonitor.exe`, embedding `Assets\app.ico`.
- `test.ps1` compiles `tests\UrlCheckerTests.cs` with the non-UI source files and runs it. The tests start a loopback HTTP server and cover URL/target parsing, settings and v1.0.0 migration, Change State vs. Verbose logging, icon colours, Full/Reachable behaviour, timeouts and simulated loss of connectivity.
- `build-installer.ps1` reads the version from `src\AppInfo.cs`, builds the app (skip with `-SkipAppBuild` if it is already current), and compiles `installer\UrlMonitor.iss`. It prints the installer's SHA-256 when finished.
- `tools\Generate-AppIcon.ps1` re-creates `Assets\app.ico` if the icon needs changing.

The installer, settings panel, tray menu and logging were also verified interactively on Windows 11. The full installer/uninstaller flow (files, Start Menu shortcuts, startup entry, Apps list entry and uninstall cleanup) was exercised with a non-elevated test build; the production build differs only in requiring UAC and installing under `C:\Program Files`. The unattended-update path was tested the same way: a silent setup run while the installed app was running stopped the old process, replaced the files and automatically started the new process; a silent uninstall while it was running stopped it without restarting.

## Project layout

| Path | Purpose |
| --- | --- |
| `dist\UrlMonitor.exe` | Built application. |
| `dist\URLMonitor-Setup-1.0.3.exe` | Inno Setup installer (installs to `C:\Program Files\URL Monitor`, adds startup entry, closes/restarts a running instance during updates). |
| `src\Program.cs` | Entry point and single-instance mutex. |
| `src\AppInfo.cs` | Product name, version, author and website constants. |
| `src\UrlMonitorContext.cs` | Tray icon, menu, polling loop, blinking, settings application and lifecycle. |
| `src\SettingsForm.cs` | Three-tab settings panel (Monitor, Logging, About) with validation. |
| `src\ToggleSwitch.cs` | Owner-drawn on/off switch used for the logging toggle. |
| `src\UrlChecker.cs` | Full/Reachable checks, ping, timeouts, connectivity probes and status classification. |
| `src\MonitorTarget.cs` | Target parsing for URLs, host names, IPv4 and IPv6 addresses. |
| `src\AppSettings.cs` | Settings model, v2 settings file format and v1.0.0 migration. |
| `src\FileLogger.cs` | Change State and Verbose logging, log file validation and write-error handling. |
| `src\IconFactory.cs` | Runtime drawing of the green (deeper green), amber, red (bright/dim) and grey icons. |
| `src\UrlHelper.cs` | URL normalization (adds `https://` when no scheme is given). |
| `src\NativeMethods.cs` | `DestroyIcon` P/Invoke used when creating icons from bitmaps. |
| `src\IndicatorState.cs` | Checking / Online / Offline / NoInternet enum. |
| `src\Properties\AssemblyInfo.cs` | Assembly metadata (version 1.0.3.0). |
| `installer\UrlMonitor.iss` | Inno Setup script (install location, shortcuts, startup entry, uninstaller, stop/restart running instance for unattended updates). |
| `.github\workflows\winget-release.yml` | On each published release, submits an updated winget manifest via `wingetcreate` (requires the `WINGET_TOKEN` secret once the package is listed). |
| `Assets\app.ico` | Application icon, generated by `tools\Generate-AppIcon.ps1`. |
| `tests\UrlCheckerTests.cs`, `test.ps1` | Automated tests. |
| `build.ps1`, `build-installer.ps1` | Application and installer build scripts. |

## Notes and limitations

- **Full** treats any 4xx/5xx response as Offline; **Reachable** treats any HTTP response or ping reply as Online. Pick the mode that matches what you want to watch.
- In Reachable mode the ping can succeed even when the web page or port is broken, because the host itself is reachable.
- On networks that block both probe endpoints, a failing target is reported as **No internet connection** even if other sites work.
- ICMP ping may be blocked by some hosts or firewalls; such targets may show Offline in Reachable mode unless they also answer HTTP. Full mode only uses HTTP.
- Proxies that require interactive authentication are not handled.
- The installer binaries are not code-signed.
