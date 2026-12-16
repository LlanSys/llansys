namespace LlanSys.Web.Domain.Features.Legal;

/// <summary>
/// Evidence that a person accepted a specific published version of a legal document, and in what context
/// (for example a trial request). Never changed after it is written. RevisionNumber 0 means the document had
/// no published version yet, so the draft supplied on request applied.
/// </summary>
public sealed class LegalAcceptance
{
    private LegalAcceptance()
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

    public int RevisionNumber
    {
        get; private set;
    }

    public string Email { get; private set; } = string.Empty;

    public string Context { get; private set; } = string.Empty;

    public Guid? ReferenceId
    {
        get; private set;
    }

    public string? IpAddress
    {
        get; private set;
    }

    public DateTimeOffset AcceptedAt
    {
        get; private set;
    }

    public static LegalAcceptance Record(LegalDocumentKind kind, int revisionNumber, string email, string context, Guid? referenceId, string? ipAddress, DateTimeOffset now)
    {
        return new LegalAcceptance
        {
            Id = Guid.CreateVersion7(),
            Kind = kind,
            RevisionNumber = revisionNumber,
            Email = email.Trim().ToLowerInvariant(),
            Context = context,
            ReferenceId = referenceId,
            IpAddress = ipAddress,
            AcceptedAt = now
        };
    }
}
