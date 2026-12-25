using System;
using System.Net;
using System.Net.Sockets;

namespace UrlMonitor
{
    internal enum MonitorMode
    {
        Full,
        Reachable
    }

    /// <summary>
    /// A validated monitoring target. "Full" requires a complete HTTP(S) URL, while
    /// "Reachable" also accepts bare host names and IP addresses.
    /// </summary>
    internal sealed class MonitorTarget
    {
        private MonitorTarget()
        {
        }

        /// <summary>The target text as entered by the user (trimmed).</summary>
        public string Input { get; private set; }

        public MonitorMode Mode { get; private set; }

        /// <summary>Normalized URL for Full mode; the trimmed input for Reachable mode.</summary>
        public string Display { get; private set; }

        /// <summary>The HTTP(S) URL used for the request part of a check.</summary>
        public Uri HttpUri { get; private set; }

        /// <summary>The host or IP address used for the ping part of a Reachable check.</summary>
        public string PingHost { get; private set; }

        public static bool TryParse(string input, MonitorMode mode, out MonitorTarget target, out string error)
        {
            target = null;
            error = null;

            if (string.IsNullOrWhiteSpace(input))
            {
                error = "Enter a URL or IP address to monitor.";
                return false;
            }

            string text = input.Trim();
            if (ContainsWhitespace(text))
            {
                error = "The address cannot contain spaces. Use %20 in a URL path if you need a space.";
                return false;
            }

            if (mode == MonitorMode.Full)
            {
                return TryParseFull(text, out target, out error);
            }

            return TryParseReachable(text, out target, out error);
        }

        public static string ModeText(MonitorMode mode)
        {
            return mode == MonitorMode.Reachable ? "Reachable" : "Full";
        }

        private static bool TryParseFull(string text, out MonitorTarget target, out string error)
        {
            target = null;
            error = null;

            string normalized;
            if (!UrlHelper.TryNormalize(text, out normalized))
            {
                error = "Enter a valid URL, for example www.google.com or https://example.com/status.";
                return false;
            }

            Uri uri;
            if (!Uri.TryCreate(normalized, UriKind.Absolute, out uri) || string.IsNullOrEmpty(uri.Host))
            {
                error = "Enter a valid URL, for example www.google.com or https://example.com/status.";
                return false;
            }

            target = new MonitorTarget
            {
                Input = text,
                Mode = MonitorMode.Full,
                Display = normalized,
                HttpUri = uri,
                PingHost = null
            };
            return true;
        }

        private static bool TryParseReachable(string text, out MonitorTarget target, out string error)
        {
            target = null;
            error = null;

            const string errorMessage = "Enter a URL (http:// or https://), a host name, or an IP address, for example www.google.com or 192.168.1.10.";

            Uri httpUri;
            string host;

            if (text.IndexOf("://", StringComparison.Ordinal) >= 0)
            {
                Uri uri;
                if (!Uri.TryCreate(text, UriKind.Absolute, out uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                    string.IsNullOrEmpty(uri.Host))
                {
                    error = errorMessage;
                    return false;
                }

                httpUri = uri;
                host = uri.DnsSafeHost;
            }
            else
            {
                IPAddress literal;
                if (text[0] != '[' &&
                    IPAddress.TryParse(text, out literal) &&
                    literal.AddressFamily == AddressFamily.InterNetworkV6)
                {
                    // A bare IPv6 literal needs brackets when it is embedded in a URL.
                    // Bracketed forms like [::1]:8080 go through the Uri branch below so
                    // their port and path are preserved.
                    host = literal.ToString();
                    httpUri = new Uri("https://[" + host + "]/");
                }
                else
                {
                    Uri uri;
                    if (!Uri.TryCreate("https://" + text, UriKind.Absolute, out uri) || string.IsNullOrEmpty(uri.Host))
                    {
                        error = errorMessage;
                        return false;
                    }

                    httpUri = uri;
                    host = uri.DnsSafeHost;
                }
            }

            host = TrimBrackets(host);
            IPAddress parsedAddress;
            if (!string.IsNullOrEmpty(host) && IPAddress.TryParse(host, out parsedAddress))
            {
                // Normalize IPv6 addresses (Uri expands them to their long form).
                host = parsedAddress.ToString();
            }

            if (string.IsNullOrEmpty(host) || !IsValidHost(host))
            {
                error = errorMessage;
                return false;
            }

            target = new MonitorTarget
            {
                Input = text,
                Mode = MonitorMode.Reachable,
                Display = text,
                HttpUri = httpUri,
                PingHost = host
            };
            return true;
        }

        private static bool IsValidHost(string host)
        {
            IPAddress address;
            if (IPAddress.TryParse(host, out address))
            {
                return true;
            }

            UriHostNameType hostType = Uri.CheckHostName(host);
            return hostType == UriHostNameType.Dns || hostType == UriHostNameType.IPv4 || hostType == UriHostNameType.IPv6;
        }

        private static string TrimBrackets(string host)
        {
            if (host == null)
            {
                return string.Empty;
            }

            if (host.Length > 1 && host[0] == '[' && host[host.Length - 1] == ']')
            {
                return host.Substring(1, host.Length - 2);
            }

            return host;
        }

        private static bool ContainsWhitespace(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsWhiteSpace(text[i]))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
