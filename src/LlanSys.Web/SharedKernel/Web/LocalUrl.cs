namespace LlanSys.Web.SharedKernel.Web;

public static class LocalUrl
{
    /// <summary>Returns <paramref name="url"/> only if it is a local path, preventing open redirects.</summary>
    public static string OrDefault(string? url, string fallback)
    {
        return !string.IsNullOrEmpty(url)
            && url.StartsWith('/')
            && !url.StartsWith("//", StringComparison.Ordinal)
            && !url.StartsWith("/\\", StringComparison.Ordinal)
                ? url
                : fallback;
    }
}
