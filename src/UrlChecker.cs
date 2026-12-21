using System;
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

    /// <summary>
    /// Checks whether a URL responds. Any HTTP response, including 4xx/5xx, counts as
    /// Online because the host answered. When no response arrives at all, connectivity
    /// probes decide whether the problem is the URL itself (Offline) or the whole
    /// internet connection (NoInternet).
    /// </summary>
    internal sealed class UrlChecker : IDisposable
    {
        private static readonly string[] DefaultProbeUrls =
        {
            "http://www.msftconnecttest.com/connecttest.txt",
            "https://www.cloudflare.com/cdn-cgi/trace"
        };

        private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan DefaultProbeTimeout = TimeSpan.FromSeconds(5);

        private readonly HttpClient _client;
        private readonly string[] _probeUrls;
        private readonly TimeSpan _requestTimeout;
        private readonly TimeSpan _probeTimeout;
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
            : this(DefaultProbeUrls, DefaultRequestTimeout, DefaultProbeTimeout)
        {
        }

        internal UrlChecker(string[] probeUrls, TimeSpan requestTimeout, TimeSpan probeTimeout)
        {
            if (probeUrls == null)
            {
                throw new ArgumentNullException("probeUrls");
            }

            _probeUrls = (string[])probeUrls.Clone();
            _requestTimeout = requestTimeout;
            _probeTimeout = probeTimeout;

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

        public Task<CheckOutcome> CheckAsync(string url, CancellationToken cancellationToken)
        {
            return CheckAsync(url, cancellationToken, IsNetworkInterfaceAvailable);
        }

        /// <summary>
        /// Test seam: connectivity probes and the network-interface check can be substituted.
        /// </summary>
        internal async Task<CheckOutcome> CheckAsync(
            string url,
            CancellationToken cancellationToken,
            Func<bool> hasNetworkInterface)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("UrlChecker");
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return CheckOutcome.Cancelled;
            }

            try
            {
                using (CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    timeoutCts.CancelAfter(_requestTimeout);

                    using (HttpResponseMessage response = await _client
                        .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                        .ConfigureAwait(false))
                    {
                        // Any HTTP response, even 4xx/5xx, proves the host is reachable and
                        // online. Many sites answer at "/" with 404 (or block bots with 403),
                        // which still means the server itself is up.
                        return CheckOutcome.Online;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return CheckOutcome.Cancelled;
                }
            }
            catch (Exception)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return CheckOutcome.Cancelled;
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return CheckOutcome.Cancelled;
            }

            bool internetAvailable = await HasInternetConnectivityAsync(cancellationToken, hasNetworkInterface)
                .ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested)
            {
                return CheckOutcome.Cancelled;
            }

            return internetAvailable ? CheckOutcome.Offline : CheckOutcome.NoInternet;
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
