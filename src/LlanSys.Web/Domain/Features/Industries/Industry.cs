using LlanSys.Web.Domain.Features.Blog;

namespace LlanSys.Web.Domain.Features.Industries;

/// <summary>A sector we serve (schools, Saccos, clinics…), with the products that fit it. Shown on /industries.</summary>
public sealed class Industry
{
    public const int MaxImages = 6;

    private Industry()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public string? ChallengesHtml
    {
        get; set;
    }

    public string? HowWeHelpHtml
    {
        get; set;
    }

    /// <summary>Products recommended for this sector, in display order.</summary>
    public List<string> ProductSlugs { get; set; } = [];

    /// <summary>The first image is the hero image.</summary>
    public List<ContentImage> Images { get; set; } = [];

    public int DisplayOrder
    {
        get; set;
    }

    public bool IsPublished
    {
        get; private set;
    }

    public DateTimeOffset? PublishedAt
    {
        get; private set;
    }

    public DateTimeOffset UpdatedAt
    {
        get; set;
    }

    public uint Version
    {
        get; private set;
    }

    public static Industry Create()
    {
        return new()
        {
            Id = Guid.CreateVersion7()
        };
    }

    public void SetPublished(bool publish, DateTimeOffset now)
    {
        if (publish && PublishedAt is null)
        {
            PublishedAt = now;
        }

        IsPublished = publish;
    }
}
