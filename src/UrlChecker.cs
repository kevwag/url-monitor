using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace UrlMonitor
{
    internal enum CheckOutcome
    {
        Online,
        Offline,
        NoInternet,
        Cancelled
    }

    internal sealed class CheckResult
    {
        public CheckResult(CheckOutcome outcome, string detail, TimeSpan elapsed)
        {
            Outcome = outcome;
            Detail = detail;
            Elapsed = elapsed;
        }

        public CheckOutcome Outcome { get; private set; }

        /// <summary>Short human-readable reason, for example "HTTP 200" or "Ping reply".</summary>
        public string Detail { get; private set; }

        public TimeSpan Elapsed { get; private set; }
    }

    /// <summary>
    /// Checks a monitoring target in one of two modes:
    ///   Full      - GET the URL and require an HTTP 2xx or 3xx response.
    ///   Reachable - GET the URL and/or ping the host; any HTTP response or ping reply is Online.
    /// If neither responds, connectivity probes decide between Offline and NoInternet.
    /// </summary>
    internal sealed class UrlChecker : IDisposable
    {
        private enum AttemptKind
        {
            Online,
            OfflineResponse,
            NoResponse,
            Cancelled
        }

        private sealed class AttemptResult
        {
            public AttemptResult(AttemptKind kind, string detail)
            {
                Kind = kind;
                Detail = detail;
            }

            public AttemptKind Kind { get; private set; }
            public string Detail { get; private set; }
        }

        private static readonly string[] DefaultProbeUrls =
        {
            "http://www.msftconnecttest.com/connecttest.txt",
            "https://www.cloudflare.com/cdn-cgi/trace"
        };

        private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan DefaultProbeTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan DefaultPingTimeout = TimeSpan.FromSeconds(5);

        private readonly HttpClient _client;
        private readonly string[] _probeUrls;
        private readonly TimeSpan _requestTimeout;
        private readonly TimeSpan _probeTimeout;
        private readonly TimeSpan _pingTimeout;
        private readonly Func<string, CancellationToken, Task<bool>> _pingHost;
        private bool _disposed;

        static UrlChecker()
        {
            try
            {
                ServicePointManager.SecurityProtocol |=
                    SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                ServicePointManager.DefaultConnectionLimit = 16;
            }
            catch (NotSupportedException)
            {
                // Keep the runtime defaults if a protocol cannot be enabled.
            }
        }

        public UrlChecker()
            : this(DefaultProbeUrls, DefaultRequestTimeout, DefaultProbeTimeout, DefaultPingTimeout, null)
        {
        }

        internal UrlChecker(
            string[] probeUrls,
            TimeSpan requestTimeout,
            TimeSpan probeTimeout,
            TimeSpan pingTimeout,
            Func<string, CancellationToken, Task<bool>> pingHost)
        {
            if (probeUrls == null)
            {
                throw new ArgumentNullException("probeUrls");
            }

            _probeUrls = (string[])probeUrls.Clone();
            _requestTimeout = requestTimeout;
            _probeTimeout = probeTimeout;
            _pingTimeout = pingTimeout;
            _pingHost = pingHost;

            HttpClientHandler handler = new HttpClientHandler();
            handler.AllowAutoRedirect = true;
            handler.MaxAutomaticRedirections = 10;
            handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            handler.UseCookies = false;

            _client = new HttpClient(handler);
            _client.Timeout = Timeout.InfiniteTimeSpan;
            _client.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36 UrlMonitor/1.0");
            _client.DefaultRequestHeaders.TryAddWithoutValidation(
                "Accept",
                "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
            _client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.8");
            _client.DefaultRequestHeaders.TryAddWithoutValidation("Cache-Control", "no-cache");
        }

        public Task<CheckResult> CheckAsync(MonitorTarget target, CancellationToken cancellationToken)
        {
            if (target == null)
            {
                throw new ArgumentNullException("target");
            }

            return CheckAsync(target, cancellationToken, IsNetworkInterfaceAvailable);
        }

        /// <summary>Test seam: the network-interface check and ping implementation can be substituted.</summary>
        internal async Task<CheckResult> CheckAsync(
            MonitorTarget target,
            CancellationToken cancellationToken,
            Func<bool> hasNetworkInterface)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("UrlChecker");
            }

            Stopwatch stopwatch = Stopwatch.StartNew();

            if (cancellationToken.IsCancellationRequested)
            {
                return CreateCancelled(stopwatch);
            }

            string failureDetail;

            if (target.Mode == MonitorMode.Full)
            {
                AttemptResult fullAttempt = await TryFullAsync(target.HttpUri, cancellationToken).ConfigureAwait(false);
                if (fullAttempt.Kind == AttemptKind.Cancelled)
                {
                    return CreateCancelled(stopwatch);
                }

                if (fullAttempt.Kind == AttemptKind.Online)
                {
                    return new CheckResult(CheckOutcome.Online, fullAttempt.Detail, stopwatch.Elapsed);
                }

                if (fullAttempt.Kind == AttemptKind.OfflineResponse)
                {
                    // The server answered, so internet connectivity clearly exists.
                    return new CheckResult(CheckOutcome.Offline, fullAttempt.Detail, stopwatch.Elapsed);
                }

                failureDetail = fullAttempt.Detail;
            }
            else
            {
                AttemptResult reachableAttempt = await TryReachableAsync(target, cancellationToken).ConfigureAwait(false);
                if (reachableAttempt.Kind == AttemptKind.Cancelled)
                {
                    return CreateCancelled(stopwatch);
                }

                if (reachableAttempt.Kind == AttemptKind.Online)
                {
                    return new CheckResult(CheckOutcome.Online, reachableAttempt.Detail, stopwatch.Elapsed);
                }

                failureDetail = reachableAttempt.Detail;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return CreateCancelled(stopwatch);
            }

            bool internetAvailable = await HasInternetConnectivityAsync(cancellationToken, hasNetworkInterface)
                .ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested)
            {
                return CreateCancelled(stopwatch);
            }

            if (internetAvailable)
            {
                return new CheckResult(
                    CheckOutcome.Offline,
                    failureDetail + "; internet probes succeeded",
                    stopwatch.Elapsed);
            }

            return new CheckResult(
                CheckOutcome.NoInternet,
                failureDetail + "; internet probes failed",
                stopwatch.Elapsed);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _client.Dispose();
        }

        private static CheckResult CreateCancelled(Stopwatch stopwatch)
        {
            return new CheckResult(CheckOutcome.Cancelled, "Cancelled", stopwatch.Elapsed);
        }

        private static bool IsNetworkInterfaceAvailable()
        {
            try
            {
                return NetworkInterface.GetIsNetworkAvailable();
            }
            catch (NetworkInformationException)
            {
                // If the interface list cannot be read, let the probes decide.
                return true;
            }
        }

        private async Task<AttemptResult> TryFullAsync(Uri uri, CancellationToken cancellationToken)
        {
            try
            {
                using (CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    timeoutCts.CancelAfter(_requestTimeout);

                    using (HttpResponseMessage response = await _client
                        .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                        .ConfigureAwait(false))
                    {
                        int statusCode = (int)response.StatusCode;
                        bool healthy = statusCode >= 200 && statusCode < 400;
                        return new AttemptResult(
                            healthy ? AttemptKind.Online : AttemptKind.OfflineResponse,
                            "HTTP " + statusCode);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return new AttemptResult(AttemptKind.Cancelled, "Cancelled");
                }

                return new AttemptResult(AttemptKind.NoResponse, "Request timed out");
            }
            catch (Exception)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return new AttemptResult(AttemptKind.Cancelled, "Cancelled");
                }

                return new AttemptResult(AttemptKind.NoResponse, "No HTTP response");
            }
        }

        private async Task<AttemptResult> TryAnyHttpResponseAsync(Uri uri, CancellationToken cancellationToken)
        {
            try
            {
                using (CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    timeoutCts.CancelAfter(_requestTimeout);

                    using (HttpResponseMessage response = await _client
                        .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                        .ConfigureAwait(false))
                    {
                        // Any HTTP response, including 4xx/5xx, proves the host is reachable.
                        return new AttemptResult(AttemptKind.Online, "HTTP " + (int)response.StatusCode);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return new AttemptResult(AttemptKind.Cancelled, "Cancelled");
                }

                return new AttemptResult(AttemptKind.NoResponse, "Request timed out");
            }
            catch (Exception)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return new AttemptResult(AttemptKind.Cancelled, "Cancelled");
                }

                return new AttemptResult(AttemptKind.NoResponse, "No HTTP response");
            }
        }

        private async Task<AttemptResult> TryReachableAsync(MonitorTarget target, CancellationToken cancellationToken)
        {
            // Reachable means either a ping reply from the host/IP or any HTTP response from
            // the URL. Both run together and the first success wins.
            Task<bool> pingTask = SafePingAsync(target.PingHost, cancellationToken);
            Task<AttemptResult> httpTask = TryAnyHttpResponseAsync(target.HttpUri, cancellationToken);

            Task first = await Task.WhenAny(pingTask, httpTask).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                return new AttemptResult(AttemptKind.Cancelled, "Cancelled");
            }

            if (first == pingTask)
            {
                bool pingOk = await pingTask.ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    return new AttemptResult(AttemptKind.Cancelled, "Cancelled");
                }

                if (pingOk)
                {
                    return new AttemptResult(AttemptKind.Online, "Ping reply");
                }

                AttemptResult http = await httpTask.ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested || http.Kind == AttemptKind.Cancelled)
                {
                    return new AttemptResult(AttemptKind.Cancelled, "Cancelled");
                }

                if (http.Kind == AttemptKind.Online)
                {
                    return http;
                }

                return new AttemptResult(AttemptKind.NoResponse, "No ping reply and no HTTP response");
            }
            else
            {
                AttemptResult http = await httpTask.ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested || http.Kind == AttemptKind.Cancelled)
                {
                    return new AttemptResult(AttemptKind.Cancelled, "Cancelled");
                }

                if (http.Kind == AttemptKind.Online)
                {
                    return http;
                }

                bool pingOk = await pingTask.ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    return new AttemptResult(AttemptKind.Cancelled, "Cancelled");
                }

                if (pingOk)
                {
                    return new AttemptResult(AttemptKind.Online, "Ping reply");
                }

                return new AttemptResult(AttemptKind.NoResponse, "No HTTP response and no ping reply");
            }
        }

        private async Task<bool> SafePingAsync(string host, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(host) || cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            try
            {
                Func<string, CancellationToken, Task<bool>> pingDelegate = _pingHost ?? DefaultPingAsync;
                Task<bool> pingTask = pingDelegate(host, cancellationToken);
                if (pingTask == null)
                {
                    return false;
                }

                bool success = await pingTask.ConfigureAwait(false);
                return success && !cancellationToken.IsCancellationRequested;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private async Task<bool> DefaultPingAsync(string host, CancellationToken cancellationToken)
        {
            using (Ping ping = new Ping())
            {
                PingReply reply = await ping.SendPingAsync(host, (int)_pingTimeout.TotalMilliseconds)
                    .ConfigureAwait(false);
                return reply != null && reply.Status == IPStatus.Success;
            }
        }

        private async Task<bool> HasInternetConnectivityAsync(
            CancellationToken cancellationToken,
            Func<bool> hasNetworkInterface)
        {
            bool interfaceAvailable;
            try
            {
                interfaceAvailable = hasNetworkInterface == null || hasNetworkInterface();
            }
            catch (Exception)
            {
                interfaceAvailable = true;
            }

            if (!interfaceAvailable)
            {
                return false;
            }

            if (_probeUrls.Length == 0)
            {
                return true;
            }

            // Run every probe concurrently so a blocked or slow endpoint cannot delay the rest.
            Task<bool>[] tasks = new Task<bool>[_probeUrls.Length];
            for (int i = 0; i < _probeUrls.Length; i++)
            {
                tasks[i] = ProbeAsync(_probeUrls[i], cancellationToken);
            }

            bool[] results = await Task.WhenAll(tasks).ConfigureAwait(false);
            for (int i = 0; i < results.Length; i++)
            {
                if (results[i])
                {
                    return true;
                }
            }

            return false;
        }

        private async Task<bool> ProbeAsync(string probeUrl, CancellationToken cancellationToken)
        {
            try
            {
                using (CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, probeUrl))
                {
                    timeoutCts.CancelAfter(_probeTimeout);

                    using (HttpResponseMessage response = await _client
                        .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                        .ConfigureAwait(false))
                    {
                        // Reaching a known internet host and getting any HTTP response
                        // means internet connectivity exists.
                        return true;
                    }
                }
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
