namespace LlanSys.Web.Domain.Features.Proof;

/// <summary>
/// Written permission from the customer to publish what they said or what we did for them. Testimonials and case
/// studies cannot be published without it (the delivery guide forbids invented or unapproved social proof).
/// </summary>
public sealed record ConsentRecord(bool Received, string? Note, string? RecordedBy, DateTimeOffset? RecordedAt)
{
    public static readonly ConsentRecord None = new(false, null, null, null);
}

public sealed class Testimonial
{
    private Testimonial()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public string Quote { get; set; } = string.Empty;

    public string PersonName { get; set; } = string.Empty;

    public string? PersonRole
    {
        get; set;
    }

    public string? Organisation
    {
        get; set;
    }

    /// <summary>Shown on that product's page as well as the home page; null for company-wide quotes.</summary>
    public string? ProductSlug
    {
        get; set;
    }

    public Guid? LogoMediaId
    {
        get; set;
    }

    public string? LogoUrl
    {
        get; set;
    }

    public ConsentRecord Consent { get; set; } = ConsentRecord.None;

    public bool IsPublished
    {
        get; private set;
    }

    public int DisplayOrder
    {
        get; set;
    }

    public uint Version
    {
        get; private set;
    }

    public static Testimonial Create()
    {
        return new()
        {
            Id = Guid.CreateVersion7()
        };
    }

    /// <summary>False (and stays unpublished) if consent has not been recorded.</summary>
    public bool SetPublished(bool publish)
    {
        if (publish && !Consent.Received)
        {
            return false;
        }

        IsPublished = publish;
        return true;
    }
}

public sealed class CaseStudy
{
    public const int MaxImages = 8;

    private CaseStudy()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public string Slug { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Organisation { get; set; } = string.Empty;

    public string? ProductSlug
    {
        get; set;
    }

    public string Summary { get; set; } = string.Empty;

    public string? ChallengeHtml
    {
        get; set;
    }

    public string? SolutionHtml
    {
        get; set;
    }

    public string? ResultsHtml
    {
        get; set;
    }

    public List<CaseStudyImage> Images { get; set; } = [];

    public ConsentRecord Consent { get; set; } = ConsentRecord.None;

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

    public static CaseStudy Create()
    {
        return new()
        {
            Id = Guid.CreateVersion7()
        };
    }

    public bool SetPublished(bool publish, DateTimeOffset now)
    {
        if (publish && !Consent.Received)
        {
            return false;
        }

        if (publish && !IsPublished)
        {
            PublishedAt = now;
        }

        IsPublished = publish;
        return true;
    }
}

public sealed record CaseStudyImage(Guid MediaId, string Url, string Alt, string? Caption);
