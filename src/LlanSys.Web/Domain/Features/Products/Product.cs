using LlanSys.Web.Domain.Shared;

namespace LlanSys.Web.Domain.Features.Products;

public sealed class Product
{
    private Product()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public string Slug { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Tagline { get; private set; } = string.Empty;
    public string Summary { get; private set; } = string.Empty;
    public string ProblemStatement { get; private set; } = string.Empty;
    public string Audience { get; private set; } = string.Empty;
    public string AccentColor { get; private set; } = "#2563eb";
    public string Icon { get; private set; } = string.Empty;

    public ProductStatus Status
    {
        get; private set;
    }

    public PublicationStatus Publication
    {
        get; private set;
    }

    public int DisplayOrder
    {
        get; private set;
    }

    public string? DemoKey
    {
        get; private set;
    }

    public bool TrialEnabled
    {
        get; private set;
    }

    public string? SeoTitle
    {
        get; private set;
    }

    public string? SeoDescription
    {
        get; private set;
    }

    public DateTimeOffset UpdatedAt
    {
        get; private set;
    }

    public uint Version
    {
        get; private set;
    }

    public List<ProductFeature> Features { get; private set; } = [];
    public List<ProductModule> Modules { get; private set; } = [];
    public List<PricingTier> PricingTiers { get; private set; } = [];
    public List<ProductFaq> Faqs { get; private set; } = [];

    /// <summary>Screenshots uploaded in the product editor, in display order.</summary>
    public List<ProductImage> Images { get; private set; } = [];

    /// <summary>Whether the pricing tiers are shown, replaced by "Talk to us", or marked as confirmed at launch.</summary>
    public PricingDisplay PricingDisplay { get; private set; } = PricingDisplay.ConfirmedAtLaunch;

    public static Product Create(
        string slug,
        string name,
        string tagline,
        string summary,
        string problemStatement,
        string audience,
        string accentColor,
        string icon,
        ProductStatus status,
        int displayOrder,
        string? demoKey,
        bool trialEnabled,
        DateTimeOffset now)
    {
        if (!ProductRules.IsValidSlug(slug))
        {
            throw new ArgumentException("Slug must be lowercase letters, digits and hyphens.", nameof(slug));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new Product
        {
            Id = Guid.CreateVersion7(),
            Slug = slug,
            Name = name.Trim(),
            Tagline = tagline.Trim(),
            Summary = summary.Trim(),
            ProblemStatement = problemStatement.Trim(),
            Audience = audience.Trim(),
            AccentColor = accentColor,
            Icon = icon,
            Status = status,
            Publication = PublicationStatus.Draft,
            DisplayOrder = displayOrder,
            DemoKey = demoKey,
            TrialEnabled = trialEnabled && status != ProductStatus.ComingSoon,
            UpdatedAt = now
        };
    }

    public void SetContent(
        IEnumerable<ProductFeature> features,
        IEnumerable<ProductModule> modules,
        IEnumerable<PricingTier> pricingTiers,
        IEnumerable<ProductFaq> faqs)
    {
        Features = [.. features];
        Modules = [.. modules];
        PricingTiers = [.. pricingTiers];
        Faqs = [.. faqs];
    }

    public void Publish(DateTimeOffset now)
    {
        Publication = PublicationStatus.Published;
        UpdatedAt = now;
    }

    public void SetImages(IEnumerable<ProductImage> images)
    {
        var list = images.ToList();
        if (list.Count > MaxImages)
        {
            throw new ArgumentException($"A product can have at most {MaxImages} images.", nameof(images));
        }

        if (list.Any(i => string.IsNullOrWhiteSpace(i.Alt)))
        {
            throw new ArgumentException("Every image needs alt text.", nameof(images));
        }

        // Exactly one hero when there are images: the first one if none was chosen.
        var heroIndex = Math.Max(0, list.FindIndex(i => i.IsHero));
        Images = [.. list.Select((image, index) => image with { IsHero = list.Count > 0 && index == heroIndex })];
    }

    public void SetPricingDisplay(PricingDisplay display)
    {
        PricingDisplay = display;
    }

    /// <summary>A hosted demo environment of the real product, shown next to the interactive mock demo.</summary>
    public string? LiveDemoUrl
    {
        get; private set;
    }

    /// <summary>Public hint shown with the live demo link, e.g. the shared demo sign-in.</summary>
    public string? LiveDemoNote
    {
        get; private set;
    }

    public void SetLiveDemo(string? url, string? note)
    {
        url = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        if (url is not null && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
        {
            throw new ArgumentException("The live demo link must be a full https:// address.", nameof(url));
        }

        LiveDemoUrl = url;
        LiveDemoNote = url is null || string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public const int MaxImages = 12;

    public void UpdateDetails(
        string name,
        string tagline,
        string summary,
        string problemStatement,
        string audience,
        string accentColor,
        ProductStatus status,
        int displayOrder,
        string? demoKey,
        bool trialEnabled,
        string? seoTitle,
        string? seoDescription,
        PublicationStatus publication,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = name.Trim();
        Tagline = tagline.Trim();
        Summary = summary.Trim();
        ProblemStatement = problemStatement.Trim();
        Audience = audience.Trim();
        AccentColor = accentColor;
        Status = status;
        DisplayOrder = displayOrder;
        DemoKey = string.IsNullOrWhiteSpace(demoKey) ? null : demoKey.Trim();

        // A product that is not launched yet cannot take free trials; visitors join the waitlist instead.
        TrialEnabled = trialEnabled && status != ProductStatus.ComingSoon;
        SeoTitle = string.IsNullOrWhiteSpace(seoTitle) ? null : seoTitle.Trim();
        SeoDescription = string.IsNullOrWhiteSpace(seoDescription) ? null : seoDescription.Trim();
        Publication = publication;
        UpdatedAt = now;
    }
}

public enum ProductStatus
{
    ComingSoon = 0,
    Beta = 1,
    Available = 2
}

public sealed record ProductFeature(string Title, string Description, string Icon);

public sealed record ProductModule(string Name, string Description, ProductStatus Status);

public sealed record PricingTier(string Name, decimal? MonthlyPriceKes, string Unit, string Description, IReadOnlyList<string> Includes, bool Highlighted);

public sealed record ProductFaq(string Question, string Answer);

/// <summary>A screenshot owned by the product (see MediaFile). Alt text is required.</summary>
public sealed record ProductImage(Guid MediaId, string Url, string Alt, string? Caption, bool IsHero);

public enum PricingDisplay
{
    /// <summary>Show the tiers with prices.</summary>
    ShowPrices = 0,

    /// <summary>Hide prices; show "Talk to us" instead.</summary>
    TalkToUs = 1,

    /// <summary>Show the tiers marked as indicative, with prices to be confirmed at launch.</summary>
    ConfirmedAtLaunch = 2
}

public static class ProductRules
{
    public static bool IsValidSlug(string? slug)
    {
        return !string.IsNullOrWhiteSpace(slug)
        && slug.Length <= 80
        && slug.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
        && !slug.StartsWith('-')
        && !slug.EndsWith('-');
    }
}
