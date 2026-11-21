namespace LlanSys.Web.Domain.Features.Seo;

/// <summary>
/// A permanent (301) redirect kept when a published page's address changes, so links and search results that use
/// the old address keep working.
/// </summary>
public sealed class PageRedirect
{
    private PageRedirect()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    /// <summary>Lower-case path, e.g. /case-studies/old-slug.</summary>
    public string FromPath { get; private set; } = string.Empty;

    public string ToPath { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt
    {
        get; private set;
    }

    public static PageRedirect Create(string fromPath, string toPath, DateTimeOffset now)
    {
        return new PageRedirect
        {
            Id = Guid.CreateVersion7(),
            FromPath = Normalise(fromPath),
            ToPath = Normalise(toPath),
            CreatedAt = now
        };
    }

    public static string Normalise(string path)
    {
        return "/" + path.Trim().Trim('/').ToLowerInvariant();
    }
}
