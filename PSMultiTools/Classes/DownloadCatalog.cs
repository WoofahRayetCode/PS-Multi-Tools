using System;

namespace PSMultiTools.Classes;

public static class DownloadCatalog
{
    public static Uri Resolve(string? baseUrl, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new InvalidOperationException("This download needs a download server. Open Settings and set the Download server URL supplied by your server operator.");
        if (!Uri.TryCreate(baseUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var server) ||
            server.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(server.UserInfo) ||
            !string.IsNullOrEmpty(server.Query) || !string.IsNullOrEmpty(server.Fragment) ||
            server.Host.Equals("X.X.X.X", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The download server must be a valid HTTPS URL without credentials, a query, or a fragment.", nameof(baseUrl));

        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.StartsWith('/') || relativePath.Contains('\\') ||
            !Uri.TryCreate(relativePath, UriKind.Relative, out var relative))
            throw new ArgumentException("Enter a relative download path.", nameof(relativePath));

        var resolved = new Uri(server, relative);
        if (!server.IsBaseOf(resolved))
            throw new ArgumentException("The download path must stay within the configured server directory.", nameof(relativePath));
        return resolved;
    }
}
