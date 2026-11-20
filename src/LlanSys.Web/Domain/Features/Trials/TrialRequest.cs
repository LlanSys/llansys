namespace LlanSys.Web.Domain.Features.Trials;

/// <summary>A prospect's request for a free trial or a sales demo of a LlanSys product.</summary>
public sealed class TrialRequest
{
    private TrialRequest()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public Guid ProductId
    {
        get; private set;
    }

    public string CompanyName { get; private set; } = string.Empty;
    public string ContactName { get; private set; } = string.Empty;
    public string ContactEmail { get; private set; } = string.Empty;

    public string? ContactPhone
    {
        get; private set;
    }

    public OrganisationSize OrganisationSize
    {
        get; private set;
    }

    public TrialSource Source
    {
        get; private set;
    }

    public string? Notes
    {
        get; private set;
    }

    public TrialStatus Status
    {
        get; private set;
    }

    public DateTimeOffset RequestedAt
    {
        get; private set;
    }

    public uint Version
    {
        get; private set;
    }

    public static TrialRequest Submit(
        Guid productId,
        string companyName,
        string contactName,
        string contactEmail,
        string? contactPhone,
        OrganisationSize size,
        TrialSource source,
        string? notes,
        DateTimeOffset now)
    {
        return new TrialRequest
        {
            Id = Guid.CreateVersion7(),
            ProductId = productId,
            CompanyName = companyName.Trim(),
            ContactName = contactName.Trim(),
            ContactEmail = contactEmail.Trim().ToLowerInvariant(),
            ContactPhone = string.IsNullOrWhiteSpace(contactPhone) ? null : contactPhone.Trim(),
            OrganisationSize = size,
            Source = source,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            Status = TrialStatus.Requested,
            RequestedAt = now
        };
    }

    public DateTimeOffset? StatusChangedAt
    {
        get; private set;
    }

    public string? StatusChangedBy
    {
        get; private set;
    }

    /// <summary>Moves the request along its pipeline; returns false if the move is not allowed from the current state.</summary>
    public bool TransitionTo(TrialStatus next, string actor, DateTimeOffset now)
    {
        if (!TrialPipeline.CanMove(Status, next))
        {
            return false;
        }

        Status = next;
        StatusChangedAt = now;
        StatusChangedBy = actor;
        return true;
    }
}

public static class TrialPipeline
{
    private static readonly Dictionary<TrialStatus, TrialStatus[]> Allowed = new()
    {
        [TrialStatus.Requested] = [TrialStatus.Qualified, TrialStatus.Rejected],
        [TrialStatus.Qualified] = [TrialStatus.Provisioned, TrialStatus.Rejected],
        [TrialStatus.Provisioned] = [TrialStatus.Active, TrialStatus.Expired],
        [TrialStatus.Active] = [TrialStatus.Converted, TrialStatus.Expired],
        [TrialStatus.Converted] = [],
        [TrialStatus.Expired] = [TrialStatus.Qualified],
        [TrialStatus.Rejected] = [TrialStatus.Qualified]
    };

    public static IReadOnlyList<TrialStatus> NextSteps(TrialStatus current)
    {
        return Allowed[current];
    }

    public static bool CanMove(TrialStatus current, TrialStatus next)
    {
        return Allowed[current].Contains(next);
    }
}

public enum TrialStatus
{
    Requested = 0,
    Qualified = 1,
    Provisioned = 2,
    Active = 3,
    Converted = 4,
    Expired = 5,
    Rejected = 6
}

public enum TrialSource
{
    Trial = 0,
    Sales = 1
}

public enum OrganisationSize
{
    Solo = 0,
    Small = 1,
    Medium = 2,
    Large = 3
}
