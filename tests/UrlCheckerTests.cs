using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UrlMonitor;

namespace UrlMonitor.Tests
{
    /// <summary>
    /// Dependency-free tests for target parsing, settings, logging, icon colours and the
    /// Full/Reachable status classifiers. Run them with test.ps1.
    /// </summary>
    internal static class UrlCheckerTests
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            TestUrlHelper();
            TestMonitorTarget();
            TestAppSettings();
            TestIcons();
            TestFileLogger();
            TestChecker().GetAwaiter().GetResult();

            Console.WriteLine();
            Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Check(bool condition, string name, string detail = null)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("PASS  " + name + (string.IsNullOrEmpty(detail) ? "" : "  [" + detail + "]"));
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL  " + name + (string.IsNullOrEmpty(detail) ? "" : "  [" + detail + "]"));
            }
        }

        private static void TestUrlHelper()
        {
            string normalized;
            Check(UrlHelper.TryNormalize("https://example.com", out normalized) && normalized == "https://example.com/", "normalize full URL", normalized);
            Check(UrlHelper.TryNormalize("  example.com/path?q=1  ", out normalized) && normalized == "https://example.com/path?q=1", "normalize missing scheme -> https", normalized);
            Check(UrlHelper.TryNormalize("http://localhost:8080/health", out normalized) && normalized == "http://localhost:8080/health", "normalize http with port", normalized);
            Check(UrlHelper.TryNormalize("HTTPS://Example.COM/Path", out normalized) && normalized == "https://example.com/Path", "normalize scheme/host case", normalized);
            Check(!UrlHelper.TryNormalize("", out normalized), "reject empty");
            Check(!UrlHelper.TryNormalize("   ", out normalized), "reject whitespace");
            Check(!UrlHelper.TryNormalize("ftp://example.com/file", out normalized), "reject ftp scheme", normalized);
            Check(!UrlHelper.TryNormalize("not a url", out normalized), "reject text with spaces", normalized);
            Check(!UrlHelper.TryNormalize("https://", out normalized), "reject missing host", normalized);
        }

        private static void TestMonitorTarget()
        {
            MonitorTarget target;
            string error;

            Check(MonitorTarget.TryParse("www.google.com", MonitorMode.Full, out target, out error) &&
                  target.Display == "https://www.google.com/" &&
                  target.HttpUri.Scheme == "https" &&
                  target.HttpUri.Host == "www.google.com",
                  "Full: www.google.com normalizes to https URL", target == null ? error : target.Display);

            Check(MonitorTarget.TryParse("http://127.0.0.1:8080/status", MonitorMode.Full, out target, out error) &&
                  target.Display == "http://127.0.0.1:8080/status",
                  "Full: explicit http URL with port and path", target == null ? error : target.Display);

            Check(MonitorTarget.TryParse("192.168.1.10", MonitorMode.Full, out target, out error) &&
                  target.Display == "https://192.168.1.10/",
                  "Full: bare IPv4 becomes https URL", target == null ? error : target.Display);

            Check(!MonitorTarget.TryParse("ftp://example.com/file", MonitorMode.Full, out target, out error), "Full: reject ftp URL");
            Check(!MonitorTarget.TryParse("https://", MonitorMode.Full, out target, out error), "Full: reject missing host");
            Check(!MonitorTarget.TryParse("not a url", MonitorMode.Full, out target, out error), "Full: reject spaces");

            Check(MonitorTarget.TryParse("www.google.com", MonitorMode.Reachable, out target, out error) &&
                  target.Display == "www.google.com" &&
                  target.PingHost == "www.google.com" &&
                  target.HttpUri.AbsoluteUri == "https://www.google.com/",
                  "Reachable: bare host pings host and probes https URL", target == null ? error : target.PingHost);

            Check(MonitorTarget.TryParse("http://firelive.org/", MonitorMode.Reachable, out target, out error) &&
                  target.PingHost == "firelive.org" &&
                  target.HttpUri.AbsoluteUri == "http://firelive.org/",
                  "Reachable: URL keeps scheme and extracts host", target == null ? error : target.PingHost);

            Check(MonitorTarget.TryParse("192.168.1.10", MonitorMode.Reachable, out target, out error) &&
                  target.PingHost == "192.168.1.10" &&
                  target.HttpUri.AbsoluteUri == "https://192.168.1.10/",
                  "Reachable: bare IPv4", target == null ? error : target.PingHost);

            Check(MonitorTarget.TryParse("192.168.1.10:8080/status", MonitorMode.Reachable, out target, out error) &&
                  target.PingHost == "192.168.1.10" &&
                  target.HttpUri.AbsoluteUri == "https://192.168.1.10:8080/status",
                  "Reachable: IPv4 with port and path", target == null ? error : target.PingHost);

            Check(MonitorTarget.TryParse("::1", MonitorMode.Reachable, out target, out error) &&
                  target.PingHost == "::1" &&
                  target.HttpUri.Scheme == "https" &&
                  target.HttpUri.HostNameType == UriHostNameType.IPv6 &&
                  target.HttpUri.Port == 443,
                  "Reachable: bare IPv6 literal", target == null ? error : target.PingHost);

            Check(MonitorTarget.TryParse("[::1]:8080", MonitorMode.Reachable, out target, out error) &&
                  target.PingHost == "::1" &&
                  target.HttpUri.HostNameType == UriHostNameType.IPv6 &&
                  target.HttpUri.Port == 8080,
                  "Reachable: bracketed IPv6 with port", target == null ? error : target.PingHost);

            Check(!MonitorTarget.TryParse("ftp://example.com", MonitorMode.Reachable, out target, out error), "Reachable: reject ftp URL");
            Check(!MonitorTarget.TryParse("host:notaport", MonitorMode.Reachable, out target, out error), "Reachable: reject invalid port");
            Check(!MonitorTarget.TryParse("not a url", MonitorMode.Reachable, out target, out error), "Reachable: reject spaces");
            Check(!MonitorTarget.TryParse("", MonitorMode.Reachable, out target, out error), "Reachable: reject empty input");
        }

        private static void TestAppSettings()
        {
            string tempDir = CreateTempDirectory();
            try
            {
                string defaultLog = Path.Combine(tempDir, "default.log");
                AppSettings defaults = AppSettings.CreateDefault(defaultLog);
                Check(defaults.Target == "www.google.com" &&
                      defaults.MonitorMode == MonitorMode.Full &&
                      !defaults.LoggingEnabled &&
                      defaults.LogMode == LogMode.ChangeState &&
                      defaults.LogFilePath == defaultLog,
                      "default settings: www.google.com, Full, logging off, Change State");

                string newPath = Path.Combine(tempDir, "settings.txt");
                AppSettings custom = new AppSettings
                {
                    Target = "http://firelive.org/",
                    MonitorMode = MonitorMode.Reachable,
                    LoggingEnabled = true,
                    LogFilePath = Path.Combine(tempDir, "custom.log"),
                    LogMode = LogMode.Verbose
                };
                SettingsStore.Save(newPath, custom);

                bool migrated;
                AppSettings loaded = SettingsStore.Load(newPath, defaultLog, out migrated);
                Check(loaded != null && !migrated &&
                      loaded.Target == "http://firelive.org/" &&
                      loaded.MonitorMode == MonitorMode.Reachable &&
                      loaded.LoggingEnabled &&
                      loaded.LogFilePath == custom.LogFilePath &&
                      loaded.LogMode == LogMode.Verbose,
                      "new settings format round-trips all fields");

                string legacyPath = Path.Combine(tempDir, "legacy.txt");
                File.WriteAllText(legacyPath, "http://firelive.org/");
                loaded = SettingsStore.Load(legacyPath, defaultLog, out migrated);
                Check(loaded != null && migrated &&
                      loaded.Target == "http://firelive.org/" &&
                      loaded.MonitorMode == MonitorMode.Reachable &&
                      !loaded.LoggingEnabled &&
                      loaded.LogFilePath == defaultLog &&
                      loaded.LogMode == LogMode.ChangeState,
                      "v1.0.0 URL-only file migrates to Reachable with logging off");

                File.WriteAllText(legacyPath, "not a valid target");
                Check(SettingsStore.Load(legacyPath, defaultLog, out migrated) == null, "invalid legacy settings are rejected");

                File.WriteAllText(newPath, "SettingsVersion=2\nTarget=\nMonitorType=Full\n");
                Check(SettingsStore.Load(newPath, defaultLog, out migrated) == null, "new-format file with empty target is rejected");

                File.WriteAllText(newPath,
                    "SettingsVersion=2\nTarget=www.google.com\nMonitorType=Full\nLoggingEnabled=true\nLogFilePath=relative.log\nLogMode=Verbose\n");
                loaded = SettingsStore.Load(newPath, defaultLog, out migrated);
                Check(loaded != null && loaded.LogFilePath == defaultLog && loaded.LogMode == LogMode.Verbose,
                      "relative stored log path falls back to default");
            }
            finally
            {
                DeleteDirectoryQuietly(tempDir);
            }
        }

        private static void TestIcons()
        {
            foreach (IndicatorState state in Enum.GetValues(typeof(IndicatorState)))
            {
                using (Icon icon = IconFactory.Create(state, false))
                {
                    Check(icon != null && icon.Width == 32 && icon.Height == 32, "icon created for " + state, icon == null ? "null" : icon.Width + "x" + icon.Height);
                }
            }

            using (Bitmap bitmap = IconFactory.Create(IndicatorState.Online, false).ToBitmap())
            {
                Color color = bitmap.GetPixel(16, 6);
                Check(color.G > color.R + 60 && color.G > color.B + 40 && color.R < 120, "online icon is a deeper green", color.ToString());
            }
            using (Bitmap bitmap = IconFactory.Create(IndicatorState.Offline, false).ToBitmap())
            {
                Color color = bitmap.GetPixel(16, 6);
                Check(color.R > color.G && color.G > color.B && (color.R - color.B) > 60, "offline icon is amber", color.ToString());
            }
            using (Bitmap bitmap = IconFactory.Create(IndicatorState.NoInternet, false).ToBitmap())
            {
                Color color = bitmap.GetPixel(16, 6);
                Check(color.R > color.G + 50 && color.R > color.B + 50, "no-internet icon is red", color.ToString());
            }
            using (Bitmap bitmap = IconFactory.Create(IndicatorState.NoInternet, true).ToBitmap())
            {
                Color color = bitmap.GetPixel(16, 6);
                Check(color.A < 100, "dimmed no-internet icon is translucent (blink phase)", color.ToString());
            }
            using (Bitmap bitmap = IconFactory.Create(IndicatorState.Checking, false).ToBitmap())
            {
                Color color = bitmap.GetPixel(16, 6);
                Check(Math.Abs(color.R - color.G) < 60 && color.B > color.R, "checking icon is slate grey", color.ToString());
            }
        }

        private static void TestFileLogger()
        {
            string tempDir = CreateTempDirectory();
            try
            {
                MonitorTarget target = RequireTarget("www.google.com", MonitorMode.Full);
                MonitorTarget reachableTarget = RequireTarget("http://firelive.org/", MonitorMode.Reachable);
                CheckResult online = new CheckResult(CheckOutcome.Online, "HTTP 200", TimeSpan.FromMilliseconds(120));
                CheckResult online404 = new CheckResult(CheckOutcome.Online, "HTTP 404", TimeSpan.FromMilliseconds(95));
                CheckResult offline = new CheckResult(CheckOutcome.Offline, "HTTP 404", TimeSpan.FromMilliseconds(80));
                CheckResult noInternet = new CheckResult(CheckOutcome.NoInternet, "No HTTP response; internet probes failed", TimeSpan.FromMilliseconds(5000));

                // Change State: baseline, then only real transitions.
                string changePath = Path.Combine(tempDir, "change.log");
                using (FileLogger logger = new FileLogger())
                {
                    AppSettings settings = new AppSettings
                    {
                        Target = "www.google.com",
                        MonitorMode = MonitorMode.Full,
                        LoggingEnabled = true,
                        LogFilePath = changePath,
                        LogMode = LogMode.ChangeState
                    };
                    logger.Configure(settings, null, true);
                    logger.LogCheck(online, target);        // baseline, not a change
                    logger.LogCheck(online, target);        // unchanged
                    logger.LogCheck(offline, target);       // Online -> Offline
                    logger.LogCheck(noInternet, target);    // Offline -> No internet connection
                    logger.LogCheck(noInternet, target);    // unchanged
                    logger.LogCheck(online, target);        // No internet connection -> Online
                }

                string changeText = File.ReadAllText(changePath);
                Check(CountOccurrences(changeText, "[State change]") == 3, "Change State logs only the three transitions", "count=" + CountOccurrences(changeText, "[State change]"));
                Check(CountOccurrences(changeText, "[Check]") == 0, "Change State writes no per-check entries");
                Check(changeText.Contains("Online -> Offline"), "Change State records Online -> Offline");
                Check(changeText.Contains("Offline -> No internet connection"), "Change State records Offline -> No internet connection");
                Check(changeText.Contains("No internet connection -> Online"), "Change State records recovery to Online");
                Check(changeText.Contains("URL Monitor v1.0.1") && changeText.Contains("Logging: Change State"), "log header shows version and mode");

                // Seeded baseline: no entry for the current state, only later changes.
                string seededPath = Path.Combine(tempDir, "seeded.log");
                using (FileLogger logger = new FileLogger())
                {
                    AppSettings settings = new AppSettings
                    {
                        Target = "http://firelive.org/",
                        MonitorMode = MonitorMode.Reachable,
                        LoggingEnabled = true,
                        LogFilePath = seededPath,
                        LogMode = LogMode.ChangeState
                    };
                    logger.Configure(settings, IndicatorState.Online, true);
                    logger.LogCheck(online404, reachableTarget);   // same as seed
                    logger.LogCheck(offline, reachableTarget);     // Online -> Offline
                }

                string seededText = File.ReadAllText(seededPath);
                Check(CountOccurrences(seededText, "[State change]") == 1 && seededText.Contains("Online -> Offline"),
                      "seeded baseline prevents a duplicate initial entry");

                // Verbose: every result is recorded.
                string verbosePath = Path.Combine(tempDir, "verbose.log");
                using (FileLogger logger = new FileLogger())
                {
                    AppSettings settings = new AppSettings
                    {
                        Target = "www.google.com",
                        MonitorMode = MonitorMode.Full,
                        LoggingEnabled = true,
                        LogFilePath = verbosePath,
                        LogMode = LogMode.Verbose
                    };
                    logger.Configure(settings, null, true);
                    logger.LogCheck(online, target);
                    logger.LogCheck(online, target);
                    logger.LogCheck(offline, target);
                    logger.LogCheck(noInternet, target);
                }

                string verboseText = File.ReadAllText(verbosePath);
                Check(CountOccurrences(verboseText, "[Check]") == 4, "Verbose logs every check", "count=" + CountOccurrences(verboseText, "[Check]"));
                Check(CountOccurrences(verboseText, "[State change]") == 0, "Verbose does not add Change State entries");
                Check(verboseText.Contains("[Check] Offline (HTTP 404") && verboseText.Contains("Logging: Verbose"), "Verbose entries include status, detail and mode");

                // Disabled logging writes nothing.
                string disabledPath = Path.Combine(tempDir, "disabled.log");
                using (FileLogger logger = new FileLogger())
                {
                    AppSettings settings = new AppSettings
                    {
                        Target = "www.google.com",
                        MonitorMode = MonitorMode.Full,
                        LoggingEnabled = false,
                        LogFilePath = disabledPath,
                        LogMode = LogMode.Verbose
                    };
                    logger.Configure(settings, null, true);
                    logger.LogCheck(online, target);
                }

                Check(!File.Exists(disabledPath), "disabled logging creates no file and writes no entries");

                // Unusable path raises WriteFailed instead of throwing.
                using (FileLogger logger = new FileLogger())
                {
                    string failure = null;
                    logger.WriteFailed += delegate(object sender, string message) { failure = message; };
                    AppSettings settings = new AppSettings
                    {
                        Target = "www.google.com",
                        MonitorMode = MonitorMode.Full,
                        LoggingEnabled = true,
                        LogFilePath = tempDir,
                        LogMode = LogMode.ChangeState
                    };
                    logger.Configure(settings, null, true);
                    logger.LogCheck(online, target);
                    Check(!string.IsNullOrEmpty(failure), "unusable log path reports WriteFailed without throwing");
                }

                string fullPath;
                string error;
                string activePath = Path.Combine(tempDir, "active.log");
                using (FileLogger logger = new FileLogger())
                {
                    AppSettings settings = new AppSettings
                    {
                        Target = "www.google.com",
                        MonitorMode = MonitorMode.Full,
                        LoggingEnabled = true,
                        LogFilePath = activePath,
                        LogMode = LogMode.Verbose
                    };
                    logger.Configure(settings, null, true);
                    Check(FileLogger.ValidateLogFilePath(activePath, true, out fullPath, out error) && fullPath == activePath,
                          "validate log path: succeeds while logging is actively writing that file", error);
                }

                Check(!FileLogger.ValidateLogFilePath("", false, out fullPath, out error), "validate log path: reject empty");
                Check(!FileLogger.ValidateLogFilePath("relative.log", false, out fullPath, out error), "validate log path: reject relative path");
                Check(!FileLogger.ValidateLogFilePath(tempDir, false, out fullPath, out error), "validate log path: reject folder");
                string validPath = Path.Combine(tempDir, "sub", "valid.log");
                Check(FileLogger.ValidateLogFilePath(validPath, true, out fullPath, out error) && File.Exists(validPath) && fullPath == validPath,
                      "validate log path: creates folder and writable file", error);
            }
            finally
            {
                DeleteDirectoryQuietly(tempDir);
            }
        }

        private static async Task TestChecker()
        {
            using (LocalServer server = new LocalServer())
            {
                server.Start();
                string root = "http://127.0.0.1:" + server.Port;
                string[] workingProbes = new[] { root + "/ok" };
                string unreachable = "http://127.0.0.1:" + GetUnusedPort() + "/";

                // ----- Full mode -----
                using (UrlChecker checker = new UrlChecker(
                    workingProbes,
                    TimeSpan.FromMilliseconds(700),
                    TimeSpan.FromMilliseconds(500),
                    TimeSpan.FromMilliseconds(300),
                    null))
                {
                    Check((await checker.CheckAsync(RequireTarget(root + "/ok", MonitorMode.Full), CancellationToken.None)).Outcome == CheckOutcome.Online, "Full: 200 is Online");
                    Check((await checker.CheckAsync(RequireTarget(root + "/redirect", MonitorMode.Full), CancellationToken.None)).Outcome == CheckOutcome.Online, "Full: 302 -> 200 is Online");

                    CheckResult missing = await checker.CheckAsync(RequireTarget(root + "/missing", MonitorMode.Full), CancellationToken.None);
                    Check(missing.Outcome == CheckOutcome.Offline && missing.Detail == "HTTP 404", "Full: 404 is Offline", missing.Outcome + " / " + missing.Detail);

                    CheckResult errorResult = await checker.CheckAsync(RequireTarget(root + "/error", MonitorMode.Full), CancellationToken.None);
                    Check(errorResult.Outcome == CheckOutcome.Offline && errorResult.Detail == "HTTP 500", "Full: 500 is Offline", errorResult.Outcome + " / " + errorResult.Detail);

                    Check((await checker.CheckAsync(RequireTarget(root + "/slow", MonitorMode.Full), CancellationToken.None)).Outcome == CheckOutcome.Offline, "Full: timeout + working probes is Offline");
                    Check((await checker.CheckAsync(RequireTarget(unreachable, MonitorMode.Full), CancellationToken.None)).Outcome == CheckOutcome.Offline, "Full: connection refused + working probe is Offline");

                    CancellationTokenSource preCancelled = new CancellationTokenSource();
                    preCancelled.Cancel();
                    Check((await checker.CheckAsync(RequireTarget(root + "/ok", MonitorMode.Full), preCancelled.Token)).Outcome == CheckOutcome.Cancelled, "Full: pre-cancelled token returns Cancelled");

                    CancellationTokenSource during = new CancellationTokenSource();
                    Task<CheckResult> slowTask = checker.CheckAsync(RequireTarget(root + "/slow", MonitorMode.Full), during.Token);
                    await Task.Delay(80);
                    during.Cancel();
                    Check((await slowTask).Outcome == CheckOutcome.Cancelled, "Full: cancel during request returns Cancelled");
                }

                using (UrlChecker checker = new UrlChecker(
                    new[] { root + "/slow" },
                    TimeSpan.FromMilliseconds(700),
                    TimeSpan.FromMilliseconds(600),
                    TimeSpan.FromMilliseconds(300),
                    null))
                {
                    Check((await checker.CheckAsync(RequireTarget(unreachable, MonitorMode.Full), CancellationToken.None)).Outcome == CheckOutcome.NoInternet, "Full: failing URL + probe timeout is NoInternet");
                    Check((await checker.CheckAsync(RequireTarget(unreachable, MonitorMode.Full), CancellationToken.None, delegate { return false; })).Outcome == CheckOutcome.NoInternet, "Full: no network interface is NoInternet");
                    Check((await checker.CheckAsync(RequireTarget(root + "/ok", MonitorMode.Full), CancellationToken.None)).Outcome == CheckOutcome.Online, "Full: working URL is Online even when probes fail");
                }

                using (UrlChecker checker = new UrlChecker(
                    new[] { unreachable, root + "/slow" },
                    TimeSpan.FromMilliseconds(700),
                    TimeSpan.FromMilliseconds(300),
                    TimeSpan.FromMilliseconds(300),
                    null))
                {
                    Check((await checker.CheckAsync(RequireTarget(root + "/slow", MonitorMode.Full), CancellationToken.None)).Outcome == CheckOutcome.NoInternet, "Full: request timeout + failing probes is NoInternet");
                }

                // ----- Reachable mode -----
                string capturedHost = null;
                Func<string, CancellationToken, Task<bool>> pingTrue = delegate(string host, CancellationToken token)
                {
                    capturedHost = host;
                    return Task.FromResult(true);
                };
                Func<string, CancellationToken, Task<bool>> pingFalse = delegate(string host, CancellationToken token)
                {
                    return Task.FromResult(false);
                };

                using (UrlChecker checker = new UrlChecker(
                    workingProbes,
                    TimeSpan.FromMilliseconds(700),
                    TimeSpan.FromMilliseconds(500),
                    TimeSpan.FromMilliseconds(300),
                    pingTrue))
                {
                    CheckResult byPing = await checker.CheckAsync(RequireTarget(root + "/missing", MonitorMode.Reachable), CancellationToken.None);
                    Check(byPing.Outcome == CheckOutcome.Online, "Reachable: ping success is Online even when URL returns 404", byPing.Detail);
                    Check(capturedHost == "127.0.0.1", "Reachable: pings the URL's host", capturedHost);

                    Check((await checker.CheckAsync(RequireTarget(unreachable, MonitorMode.Reachable), CancellationToken.None)).Outcome == CheckOutcome.Online, "Reachable: ping success is Online even when HTTP fails");
                }

                using (UrlChecker checker = new UrlChecker(
                    workingProbes,
                    TimeSpan.FromMilliseconds(700),
                    TimeSpan.FromMilliseconds(500),
                    TimeSpan.FromMilliseconds(300),
                    pingFalse))
                {
                    CheckResult byHttp = await checker.CheckAsync(RequireTarget(root + "/missing", MonitorMode.Reachable), CancellationToken.None);
                    Check(byHttp.Outcome == CheckOutcome.Online && byHttp.Detail == "HTTP 404", "Reachable: any HTTP response is Online when ping fails", byHttp.Outcome + " / " + byHttp.Detail);
                    Check((await checker.CheckAsync(RequireTarget(root + "/error", MonitorMode.Reachable), CancellationToken.None)).Outcome == CheckOutcome.Online, "Reachable: HTTP 500 response is Online when ping fails");

                    string unusedAddress = "http://127.0.0.1:" + GetUnusedPort() + "/";
                    Check((await checker.CheckAsync(RequireTarget(unusedAddress, MonitorMode.Reachable), CancellationToken.None)).Outcome == CheckOutcome.Offline, "Reachable: ping and HTTP both fail + working probes is Offline");
                    Check((await checker.CheckAsync(RequireTarget(root + "/slow", MonitorMode.Reachable), CancellationToken.None)).Outcome == CheckOutcome.Offline, "Reachable: HTTP timeout and ping failure + working probes is Offline");
                }

                using (UrlChecker checker = new UrlChecker(
                    new[] { root + "/slow" },
                    TimeSpan.FromMilliseconds(700),
                    TimeSpan.FromMilliseconds(500),
                    TimeSpan.FromMilliseconds(300),
                    pingFalse))
                {
                    string unusedAddress = "http://127.0.0.1:" + GetUnusedPort() + "/";
                    Check((await checker.CheckAsync(RequireTarget(unusedAddress, MonitorMode.Reachable), CancellationToken.None)).Outcome == CheckOutcome.NoInternet, "Reachable: ping and HTTP both fail + probes fail is NoInternet");
                    Check((await checker.CheckAsync(RequireTarget(root + "/slow", MonitorMode.Reachable), CancellationToken.None)).Outcome == CheckOutcome.NoInternet, "Reachable: timeout + failing probes is NoInternet");
                    Check((await checker.CheckAsync(RequireTarget(unusedAddress, MonitorMode.Reachable), CancellationToken.None, delegate { return false; })).Outcome == CheckOutcome.NoInternet, "Reachable: no network interface is NoInternet");
                }
            }
        }

        private static MonitorTarget RequireTarget(string input, MonitorMode mode)
        {
            MonitorTarget target;
            string error;
            if (!MonitorTarget.TryParse(input, mode, out target, out error))
            {
                throw new InvalidOperationException("Test target is invalid: " + input + " (" + error + ")");
            }

            return target;
        }

        private static int CountOccurrences(string text, string value)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += value.Length;
            }

            return count;
        }

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "UrlMonitorTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void DeleteDirectoryQuietly(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (Exception)
            {
            }
        }

        private static int GetUnusedPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }

    /// <summary>Minimal HTTP server on 127.0.0.1 used only by the tests.</summary>
    internal sealed class LocalServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        public LocalServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
        }

        public int Port
        {
            get { return ((IPEndPoint)_listener.LocalEndpoint).Port; }
        }

        public void Start()
        {
            _listener.Start();
            Task.Factory.StartNew(AcceptLoop, TaskCreationOptions.LongRunning);
        }

        private void AcceptLoop()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    return;
                }

                Task.Factory.StartNew(delegate { HandleClient(client); }, TaskCreationOptions.LongRunning);
            }
        }

        private static void HandleClient(TcpClient client)
        {
            try
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = 2000;
                    byte[] buffer = new byte[8192];
                    int total = 0;
                    while (total < buffer.Length)
                    {
                        int read = stream.Read(buffer, total, buffer.Length - total);
                        if (read <= 0)
                        {
                            break;
                        }

                        total += read;
                        if (Encoding.ASCII.GetString(buffer, 0, total).Contains("\r\n\r\n"))
                        {
                            break;
                        }
                    }

                    string request = Encoding.ASCII.GetString(buffer, 0, total);
                    string firstLine = request.Split(new[] { "\r\n" }, StringSplitOptions.None)[0];
                    string[] parts = firstLine.Split(' ');
                    string path = parts.Length > 1 ? parts[1] : "/";

                    if (path == "/slow")
                    {
                        Thread.Sleep(1500);
                    }

                    int status;
                    string reason;
                    string extraHeaders = "";
                    if (path == "/ok" || path == "/slow")
                    {
                        status = 200;
                        reason = "OK";
                    }
                    else if (path == "/redirect")
                    {
                        status = 302;
                        reason = "Found";
                        extraHeaders = "Location: /ok\r\n";
                    }
                    else if (path == "/missing")
                    {
                        status = 404;
                        reason = "Not Found";
                    }
                    else
                    {
                        status = 500;
                        reason = "Internal Server Error";
                    }

                    string response = "HTTP/1.1 " + status + " " + reason + "\r\n" +
                                      "Content-Length: 0\r\n" +
                                      "Connection: close\r\n" +
                                      extraHeaders + "\r\n";
                    byte[] bytes = Encoding.ASCII.GetBytes(response);
                    try
                    {
                        stream.Write(bytes, 0, bytes.Length);
                    }
                    catch (IOException)
                    {
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            try
            {
                _listener.Stop();
            }
            catch (Exception)
            {
            }
            _cts.Dispose();
        }
    }
}
