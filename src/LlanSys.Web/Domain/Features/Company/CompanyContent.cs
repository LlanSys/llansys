namespace LlanSys.Web.Domain.Features.Company;

/// <summary>Company contact and registration details (one row). Empty fields are shown as "Coming soon" or hidden.</summary>
public sealed class CompanyDetails
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    public Guid Id { get; private set; } = SingletonId;

    public string? LegalName
    {
        get; set;
    }

    public string? TradingName
    {
        get; set;
    }

    public string? RegistrationNumber
    {
        get; set;
    }

    public string? Address
    {
        get; set;
    }

    public string? Phone
    {
        get; set;
    }

    public string? Email
    {
        get; set;
    }

    public string? OfficeHours
    {
        get; set;
    }

    /// <summary>"Get directions" link (e.g. a Google Maps share link). No embedded map, so no third-party frame.</summary>
    public string? MapLink
    {
        get; set;
    }

    public Dictionary<string, string> SocialLinks { get; set; } = [];

    public DateTimeOffset UpdatedAt
    {
        get; set;
    }

    public uint Version
    {
        get; private set;
    }

    public static readonly string[] SocialNetworks = ["LinkedIn", "Facebook", "X", "Instagram", "YouTube", "TikTok", "WhatsApp"];
}

/// <summary>The About page text (one row). Each part shows "Coming soon" until it has content.</summary>
public sealed class CompanyProfile
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000002");

    public Guid Id { get; private set; } = SingletonId;

    /// <summary>Sanitised rich text (see RichTextSanitizer).</summary>
    public string? StoryHtml
    {
        get; set;
    }

    public string? Mission
    {
        get; set;
    }

    public string? Vision
    {
        get; set;
    }

    public List<CompanyValue> Values { get; set; } = [];

    public DateTimeOffset UpdatedAt
    {
        get; set;
    }

    public uint Version
    {
        get; private set;
    }
}

public sealed record CompanyValue(string Title, string Description);

public sealed class TeamMember
{
    private TeamMember()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public string Name { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string? Bio
    {
        get; set;
    }

    public Guid? PhotoMediaId
    {
        get; set;
    }

    public string? PhotoUrl
    {
        get; set;
    }

    public int DisplayOrder
    {
        get; set;
    }

    public bool IsPublished
    {
        get; set;
    }

    public uint Version
    {
        get; private set;
    }

    public static TeamMember Create()
    {
        return new()
        {
            Id = Guid.CreateVersion7()
        };
    }
}
