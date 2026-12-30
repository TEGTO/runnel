namespace Runnel.Repositories;

// Where a remote is, for grouping and for its page in the browser. Path is without ".git".
internal sealed record RemoteAddress(string Host, string Path)
{
    public string Owner => $"{Host}/{Path[..Path.LastIndexOf('/')]}";

    // Built from checked parts and always https, because Windows would start a program just as willingly.
    public string WebPage => new UriBuilder(Uri.UriSchemeHttps, Host) { Path = Path }.Uri.AbsoluteUri;

    // Null for a folder or anything else that has no page.
    public static RemoteAddress? Parse(string url)
    {
        if (!url.Contains("://", StringComparison.Ordinal))
        {
            // git@host:owner/name. One letter in front of the colon is a drive.
            var colon = url.IndexOf(':', StringComparison.Ordinal);
            if (colon < 2)
            {
                return null;
            }

            url = $"ssh://{url[..colon]}/{url[(colon + 1)..].TrimStart('/')}";
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme is not ("https" or "http" or "ssh" or "git") || Uri.CheckHostName(address.Host) == UriHostNameType.Unknown)
        {
            return null;
        }

        var path = Uri.UnescapeDataString(address.AbsolutePath).Trim('/');
        path = path.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? path[..^4] : path;
        return path.Contains('/') ? new RemoteAddress(address.Host, path) : null;
    }
}