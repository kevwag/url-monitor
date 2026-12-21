# URL Monitor

A small Windows system-tray application that watches one URL and shows its status at a glance.

| Tray icon | Status | What it means |
| --- | --- | --- |
| Green disc with a check mark | **Online** | The URL answered with an HTTP response. Any HTTP status counts, including 403, 404 or 500, because the server is reachable. |
| Amber disc with an exclamation mark | **Offline** | The URL gave no HTTP response at all (timeout, refused connection, DNS or TLS failure), but internet connectivity probes succeeded. |
| Blinking red disc with a cross | **No internet connection** | The URL gave no response, and Windows reports no usable network interface or both independent connectivity probes failed. The icon alternates between bright and dim red every 500 ms. |
| Grey disc with three dots | **Checking...** | Transient state on startup or immediately after changing the URL. Periodic re-checks keep showing the previous status until the new result arrives. |

"Online" here means **reachable**, not "returns 200 OK". For example, `http://firelive.org/` answers `404 Not Found` from nginx even though the site is up and pingable, so it is shown as Online (green).

## Run

The prebuilt executable is `dist\UrlMonitor.exe`. It needs Windows 10/11 with the built-in .NET Framework 4.8; there is nothing to install and no admin rights are required.

- On first launch it asks for the URL to monitor (pre-filled with `https://www.google.com/`). If you cancel that prompt, the default URL is kept and remembered.
- **Right-click** the tray icon for the two menu options:
  - **Set URL...** opens a small dialog. A missing scheme is assumed to be `https://`; only `http://` and `https://` addresses are accepted.
  - **Exit** removes the icon and quits.
- **Left-click** the icon to show a balloon with the URL and the time of the last check.
- Hover over the icon to see the status and URL in a tooltip.
- Only one instance runs at a time.

Settings are saved in `%APPDATA%\UrlMonitor\settings.txt`. Delete that file (or the whole `UrlMonitor` folder) to reset the app; delete `UrlMonitor.exe` to uninstall it.

> **Windows 11 note:** New tray icons are often placed in the hidden overflow area first. Click the `^` chevron near the clock to find the icon, then drag it onto the taskbar (or enable it under **Settings > Personalization > Taskbar > Other system tray icons**). Windows remembers that choice.

## How the status is decided

- Checks run on startup, immediately after changing the URL, and then every 15 seconds after the previous check finishes.
- A check sends an HTTP `GET` request, reads only the response headers (the page body is not downloaded), follows up to 10 redirects, and times out after 10 seconds.
- **Any HTTP response** means **Online**.
- If no response arrives, the app checks whether a network interface is available and probes two independent endpoints concurrently (5 second timeout each):
  - `http://www.msftconnecttest.com/connecttest.txt`
  - `https://www.cloudflare.com/cdn-cgi/trace`
- If the interface is unavailable or both probes fail, the status is **No internet connection** (blinking red). If at least one probe gets an HTTP response, internet works and the problem is the URL itself, so the status is **Offline** (amber).

The EXE has an embedded icon and draws the tray icons in code, so there are no runtime dependencies beyond .NET Framework 4.8. It uses the system proxy settings and enables TLS 1.0/1.1/1.2 (TLS 1.2 is used whenever the server supports it).

## Build and test

No SDK, IDE or NuGet packages are needed: the build uses the C# compiler that ships with .NET Framework 4.x.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1   # -> dist\UrlMonitor.exe
powershell -ExecutionPolicy Bypass -File .\test.ps1    # runs the dependency-free tests
```

`test.ps1` compiles `tests\UrlCheckerTests.cs` together with the non-UI source files and runs it. The tests start a loopback HTTP server and cover URL normalization, icon colours, and the Online / Offline / No internet / Cancelled classification, including timeouts, 404/500 responses and simulated loss of connectivity. The blink timer and tray UI were verified interactively on Windows 11.

## Project layout

| Path | Purpose |
| --- | --- |
| `dist\UrlMonitor.exe` | Built application (about 50 KB). |
| `src\Program.cs` | Entry point and single-instance mutex. |
| `src\UrlMonitorContext.cs` | Tray icon, menu, polling, blinking, settings and lifecycle. |
| `src\UrlChecker.cs` | HTTP check, timeouts, connectivity probes and status classification. |
| `src\IconFactory.cs` | Runtime drawing of the green, amber, red (bright/dim) and grey icons. |
| `src\UrlDialog.cs` | "Set URL" dialog and validation. |
| `src\UrlHelper.cs` | URL normalization (adds `https://` when no scheme is given). |
| `src\NativeMethods.cs` | `DestroyIcon` P/Invoke used when creating icons from bitmaps. |
| `src\IndicatorState.cs` | Checking / Online / Offline / NoInternet enum. |
| `src\Properties\AssemblyInfo.cs` | Assembly metadata. |
| `Assets\app.ico` | Executable icon, generated by `tools\Generate-AppIcon.ps1`. |
| `tools\Generate-AppIcon.ps1` | Re-creates `Assets\app.ico` if it is missing or needs changing. |
| `tests\UrlCheckerTests.cs`, `test.ps1` | Automated tests. |
| `build.ps1` | Compiles `src\*.cs` into `dist\UrlMonitor.exe` with `csc.exe`. |

## Notes and limitations

- Any HTTP response counts as Online by design. A URL that returns 404 or 500 is treated as reachable; if you need "only 200–399 is online" semantics, that would be a code change in `src\UrlChecker.cs`.
- The offline vs. no-internet decision uses the two probe endpoints above. On a network that blocks both of them, a failing URL will be reported as "No internet connection" even if other sites work.
- The app does not start automatically with Windows and has no installer; create a shortcut in your Startup folder if you want that.
- Proxies that require interactive authentication are not handled.
