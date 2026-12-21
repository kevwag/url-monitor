using System;

namespace UrlMonitor
{
    internal static class UrlHelper
    {
        /// <summary>
        /// Validates a user-supplied web address and returns its normalized absolute form.
        /// A missing scheme is assumed to be https.
        /// </summary>
        public static bool TryNormalize(string input, out string normalized)
        {
            normalized = null;

            if (string.IsNullOrWhiteSpace(input))
            {
                return false;
            }

            string text = input.Trim();
            if (text.IndexOf("://", StringComparison.Ordinal) < 0)
            {
                text = "https://" + text;
            }

            Uri uri;
            if (!Uri.TryCreate(text, UriKind.Absolute, out uri))
            {
                return false;
            }

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }

            if (string.IsNullOrEmpty(uri.Host))
            {
                return false;
            }

            normalized = uri.AbsoluteUri;
            return true;
        }
    }
}
