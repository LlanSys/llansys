namespace LlanSys.Web.Domain.Features.Leads;

/// <summary>
/// Anything a visitor sends through a public form (enquiry, support, partnership, demo, newsletter, privacy request).
/// One model with a type keeps the inbox, assignment, activity log and retention in one place.
/// </summary>
public sealed class Lead
{
    private readonly List<LeadActivity> activities = [];

    private Lead()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    /// <summary>Short reference given to the visitor, e.g. LS-2611-7K3QD.</summary>
    public string Reference { get; private set; } = string.Empty;

    public LeadType Type
    {
        get; private set;
    }

    public LeadStatus Status
    {
        get; private set;
    }

    public LeadOutcome? Outcome
    {
        get; private set;
    }

    public string Name { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string? Phone
    {
        get; private set;
    }

    public string? Organisation
    {
        get; private set;
    }

    public string? ProductSlug
    {
        get; private set;
    }

    public string? Subject
    {
        get; private set;
    }

    public string? Message
    {
        get; private set;
    }

    /// <summary>Type-specific answers (support priority, preferred demo time, privacy request kind…), stored as JSON.</summary>
    public Dictionary<string, string> Details { get; private set; } = [];

    /// <summary>Separate, explicit opt-in to marketing email (never implied by submitting a form).</summary>
    public bool MarketingConsent
    {
        get; private set;
    }

    /// <summary>Salted hash of the sender's IP, kept only for abuse handling; the raw IP is never stored.</summary>
    public string? SourceIpHash
    {
        get; private set;
    }

    public string? AssignedTo
    {
        get; private set;
    }

    public DateTimeOffset ReceivedAt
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

    public IReadOnlyList<LeadActivity> Activities => activities;

    public static Lead Receive(
        LeadType type,
        string reference,
        string name,
        string email,
        string? phone,
        string? organisation,
        string? productSlug,
        string? subject,
        string? message,
        IReadOnlyDictionary<string, string> details,
        bool marketingConsent,
        string? sourceIpHash,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        var lead = new Lead
        {
            Id = Guid.CreateVersion7(),
            Reference = reference,
            Type = type,
            Status = LeadStatus.New,
            Name = name.Trim(),
            Email = email.Trim().ToLowerInvariant(),
            Phone = Clean(phone),
            Organisation = Clean(organisation),
            ProductSlug = Clean(productSlug),
            Subject = Clean(subject),
            Message = Clean(message),
            Details = details.Where(d => !string.IsNullOrWhiteSpace(d.Value)).ToDictionary(d => d.Key, d => d.Value.Trim()),
            MarketingConsent = marketingConsent,
            SourceIpHash = sourceIpHash,
            ReceivedAt = now,
            UpdatedAt = now
        };

        lead.activities.Add(LeadActivity.Create(lead.Id, "system", "Received", null, now));
        return lead;
    }

    public void AssignTo(string staffMember, string actor, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(staffMember);
        AssignedTo = staffMember;
        if (Status == LeadStatus.New)
        {
            Status = LeadStatus.Assigned;
        }

        Record(actor, $"Assigned to {staffMember}", null, now);
    }

    /// <summary>Moves the lead along its pipeline; returns false if the move is not allowed.</summary>
    public bool MoveTo(LeadStatus next, LeadOutcome? outcome, string actor, string? note, DateTimeOffset now)
    {
        if (!LeadPipeline.CanMove(Status, next) || (next == LeadStatus.Closed) != outcome.HasValue)
        {
            return false;
        }

        Status = next;
        Outcome = next == LeadStatus.Closed ? outcome : null;
        Record(actor, next == LeadStatus.Closed ? $"Closed: {outcome}" : $"Moved to {next}", note, now);
        return true;
    }

    public void AddNote(string actor, string note, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(note);
        Record(actor, "Note", note, now);
    }

    private void Record(string actor, string action, string? note, DateTimeOffset now)
    {
        activities.Add(LeadActivity.Create(Id, actor, action, Clean(note), now));
        UpdatedAt = now;
    }

    private static string? Clean(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
