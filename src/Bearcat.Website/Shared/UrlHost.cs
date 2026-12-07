namespace Bearcat.Website.Shared;

public static class UrlHost
{
    public static string? GetHostWithoutWwwPrefix(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return null;
        }

        return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? uri.Host.Substring(4)
            : uri.Host;
    }
}
