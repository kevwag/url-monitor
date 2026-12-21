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
    /// Dependency-free tests for URL normalization, icon generation and the status classifier.
    /// Run them with test.ps1. A tiny loopback HTTP server stands in for real web sites.
    /// </summary>
    internal static class UrlCheckerTests
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            TestUrlHelper();
            TestIcons();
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
                Check(color.G > color.R && color.G > color.B, "online icon is green", color.ToString());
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

        private static async Task TestChecker()
        {
            using (LocalServer server = new LocalServer())
            {
                server.Start();
                string root = "http://127.0.0.1:" + server.Port;
                string[] probes = new[] { root + "/ok" };
                string unreachable = "http://127.0.0.1:" + GetUnusedPort() + "/";

                using (UrlChecker checker = new UrlChecker(probes, TimeSpan.FromMilliseconds(700), TimeSpan.FromMilliseconds(500)))
                {
                    Check(await checker.CheckAsync(root + "/ok", CancellationToken.None) == CheckOutcome.Online, "200 is Online");
                    Check(await checker.CheckAsync(root + "/redirect", CancellationToken.None) == CheckOutcome.Online, "302 -> 200 is Online");
                    Check(await checker.CheckAsync(root + "/missing", CancellationToken.None) == CheckOutcome.Online, "404 is Online (server reachable)");
                    Check(await checker.CheckAsync(root + "/error", CancellationToken.None) == CheckOutcome.Online, "500 is Online (server reachable)");
                    Check(await checker.CheckAsync(root + "/slow", CancellationToken.None) == CheckOutcome.Offline, "request timeout + working probes is Offline");
                    Check(await checker.CheckAsync(unreachable, CancellationToken.None) == CheckOutcome.Offline, "connection refused + working probe is Offline");

                    CancellationTokenSource preCancelled = new CancellationTokenSource();
                    preCancelled.Cancel();
                    Check(await checker.CheckAsync(root + "/ok", preCancelled.Token) == CheckOutcome.Cancelled, "pre-cancelled token returns Cancelled");

                    CancellationTokenSource during = new CancellationTokenSource();
                    Task<CheckOutcome> slowTask = checker.CheckAsync(root + "/slow", during.Token);
                    await Task.Delay(80);
                    during.Cancel();
                    Check(await slowTask == CheckOutcome.Cancelled, "cancel during request returns Cancelled");
                }

                using (UrlChecker checker = new UrlChecker(new[] { root + "/slow" }, TimeSpan.FromMilliseconds(700), TimeSpan.FromMilliseconds(600)))
                {
                    Check(await checker.CheckAsync(unreachable, CancellationToken.None) == CheckOutcome.NoInternet, "failing URL + working-probe timeout is NoInternet");
                    Check(await checker.CheckAsync(unreachable, CancellationToken.None, delegate { return false; }) == CheckOutcome.NoInternet, "no network interface is NoInternet");
                    Check(await checker.CheckAsync(root + "/ok", CancellationToken.None) == CheckOutcome.Online, "working URL is Online even when probes fail");
                }

                using (UrlChecker checker = new UrlChecker(new[] { unreachable, root + "/slow" }, TimeSpan.FromMilliseconds(700), TimeSpan.FromMilliseconds(300)))
                {
                    Check(await checker.CheckAsync(root + "/slow", CancellationToken.None) == CheckOutcome.NoInternet, "timeout + failing probes is NoInternet");
                }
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
