namespace LlanSys.Web.Domain.Features.Leads;

/// <summary>Append-only log entry: who did what to a lead, and when.</summary>
public sealed class LeadActivity
{
    private LeadActivity()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public Guid LeadId
    {
        get; private set;
    }

    public string Actor { get; private set; } = string.Empty;

    public string Action { get; private set; } = string.Empty;

    public string? Note
    {
        get; private set;
    }

    public DateTimeOffset At
    {
        get; private set;
    }

    internal static LeadActivity Create(Guid leadId, string actor, string action, string? note, DateTimeOffset at)
    {
        return new LeadActivity
        {
            Id = Guid.CreateVersion7(),
            LeadId = leadId,
            Actor = actor,
            Action = action,
            Note = note,
            At = at
        };
    }
}
