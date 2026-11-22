namespace LlanSys.Web.Domain.Features.Blog;

/// <summary>An article on /blog. Drafts are only visible to staff and to people holding a preview link.</summary>
public sealed class BlogPost
{
    public const int MaxImages = 8;
    public const int MaxTags = 6;

    private BlogPost()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public string Slug { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    /// <summary>Shown on the list, in search results and on share cards.</summary>
    public string Summary { get; set; } = string.Empty;

    public string BodyHtml { get; set; } = string.Empty;

    public string AuthorName { get; set; } = string.Empty;

    /// <summary>Lowercase topic tags, e.g. "schools", "mpesa".</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>The product the post is about, if any (adds a call to action for it).</summary>
    public string? ProductSlug
    {
        get; set;
    }

    /// <summary>The first image is the cover; the rest are shown after the article.</summary>
    public List<ContentImage> Images { get; set; } = [];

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

    public static BlogPost Create()
    {
        return new()
        {
            Id = Guid.CreateVersion7()
        };
    }

    /// <summary>The first publication date is kept when a post is unpublished and published again.</summary>
    public void SetPublished(bool publish, DateTimeOffset now)
    {
        if (publish && PublishedAt is null)
        {
            PublishedAt = now;
        }

        IsPublished = publish;
    }

    public static string NormaliseTag(string tag)
    {
        var chars = tag.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        return string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
    }
}

/// <summary>An uploaded image placed in a piece of content, with its alt text and optional caption.</summary>
public sealed record ContentImage(Guid MediaId, string Url, string Alt, string? Caption);
