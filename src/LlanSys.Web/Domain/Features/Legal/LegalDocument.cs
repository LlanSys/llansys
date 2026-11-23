namespace LlanSys.Web.Domain.Features.Legal;

public enum LegalDocumentKind
{
    Privacy = 0,
    Terms = 1,
    Cookies = 2,
    Accessibility = 3,
    DataProcessing = 4,
    ServiceLevels = 5,
    Refunds = 6,
    Subprocessors = 7,
    Security = 8,
    PaymentsAddendum = 9,
    RegulatedAddendum = 10,
    HealthDataAddendum = 11,
    ChildrenAddendum = 12,
    MerchantTerms = 13
}

/// <summary>
/// A legal page. Staff edit a draft; publishing creates a numbered, permanent revision. Published revisions are
/// never changed, so the site can always say which version applied on a given date.
/// </summary>
public sealed class LegalDocument
{
    private readonly List<LegalRevision> revisions = [];

    private LegalDocument()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public LegalDocumentKind Kind
    {
        get; private set;
    }

    public string? DraftHtml
    {
        get; private set;
    }

    public DateTimeOffset? DraftUpdatedAt
    {
        get; private set;
    }

    public string? DraftUpdatedBy
    {
        get; private set;
    }

    public uint Version
    {
        get; private set;
    }

    public IReadOnlyList<LegalRevision> Revisions => revisions;

    public LegalRevision? Current => revisions.MaxBy(r => r.Number);

    public static LegalDocument Create(LegalDocumentKind kind)
    {
        return new()
        {
            Id = Guid.CreateVersion7(),
            Kind = kind
        };
    }

    public void SaveDraft(string sanitisedHtml, string actor, DateTimeOffset now)
    {
        DraftHtml = sanitisedHtml;
        DraftUpdatedAt = now;
        DraftUpdatedBy = actor;
    }

    /// <summary>Publishes the current draft as the next revision. Returns null if the draft is empty.</summary>
    public LegalRevision? Publish(string changeSummary, DateOnly effectiveFrom, string actor, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(DraftHtml) || string.IsNullOrWhiteSpace(changeSummary))
        {
            return null;
        }

        var revision = LegalRevision.Create(Id, (Current?.Number ?? 0) + 1, DraftHtml, changeSummary.Trim(), effectiveFrom, actor, now);
        revisions.Add(revision);
        return revision;
    }

    public static string Title(LegalDocumentKind kind)
    {
        return kind switch
        {
            LegalDocumentKind.Terms => "Terms of use",
            LegalDocumentKind.Cookies => "Cookie notice",
            LegalDocumentKind.Accessibility => "Accessibility statement",
            LegalDocumentKind.DataProcessing => "Data processing agreement",
            LegalDocumentKind.ServiceLevels => "Service level agreement",
            LegalDocumentKind.Refunds => "Refund and cancellation policy",
            LegalDocumentKind.Subprocessors => "Subprocessors",
            LegalDocumentKind.Security => "Security overview",
            LegalDocumentKind.PaymentsAddendum => "Payments and collections addendum",
            LegalDocumentKind.RegulatedAddendum => "Regulated customer addendum",
            LegalDocumentKind.HealthDataAddendum => "Health data and biometrics addendum",
            LegalDocumentKind.ChildrenAddendum => "Children's data addendum",
            LegalDocumentKind.MerchantTerms => "LlanPay merchant terms",
            _ => "Privacy notice"
        };
    }

    public static string Slug(LegalDocumentKind kind)
    {
        return kind switch
        {
            LegalDocumentKind.Terms => "terms",
            LegalDocumentKind.Cookies => "cookies",
            LegalDocumentKind.Accessibility => "accessibility",
            LegalDocumentKind.DataProcessing => "dpa",
            LegalDocumentKind.ServiceLevels => "sla",
            LegalDocumentKind.Refunds => "refunds",
            LegalDocumentKind.Subprocessors => "subprocessors",
            LegalDocumentKind.Security => "security",
            LegalDocumentKind.PaymentsAddendum => "legal/payments",
            LegalDocumentKind.RegulatedAddendum => "legal/regulated",
            LegalDocumentKind.HealthDataAddendum => "legal/health-data",
            LegalDocumentKind.ChildrenAddendum => "legal/children",
            LegalDocumentKind.MerchantTerms => "legal/llanpay-merchant",
            _ => "privacy"
        };
    }
}

public sealed class LegalRevision
{
    private LegalRevision()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public Guid DocumentId
    {
        get; private set;
    }

    public int Number
    {
        get; private set;
    }

    public string Html { get; private set; } = string.Empty;

    public string ChangeSummary { get; private set; } = string.Empty;

    public DateOnly EffectiveFrom
    {
        get; private set;
    }

    public string PublishedBy { get; private set; } = string.Empty;

    public DateTimeOffset PublishedAt
    {
        get; private set;
    }

    internal static LegalRevision Create(Guid documentId, int number, string html, string summary, DateOnly effectiveFrom, string actor, DateTimeOffset now)
    {
        return new LegalRevision
        {
            Id = Guid.CreateVersion7(),
            DocumentId = documentId,
            Number = number,
            Html = html,
            ChangeSummary = summary,
            EffectiveFrom = effectiveFrom,
            PublishedBy = actor,
            PublishedAt = now
        };
    }
}
