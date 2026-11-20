namespace LlanSys.Web.Domain.Features.Leads;

public enum LeadType
{
    Enquiry = 0,
    Support = 1,
    Partnership = 2,
    Demo = 3,
    Newsletter = 4,
    PrivacyRequest = 5
}

public enum LeadStatus
{
    New = 0,
    Assigned = 1,
    InProgress = 2,
    WaitingForCustomer = 3,
    Closed = 4
}

public enum LeadOutcome
{
    Resolved = 0,
    Won = 1,
    Lost = 2,
    Duplicate = 3,
    NotRelevant = 4
}

/// <summary>Allowed status moves, per the delivery guide's lead lifecycle.</summary>
public static class LeadPipeline
{
    private static readonly Dictionary<LeadStatus, LeadStatus[]> Allowed = new()
    {
        [LeadStatus.New] = [LeadStatus.Assigned, LeadStatus.InProgress, LeadStatus.Closed],
        [LeadStatus.Assigned] = [LeadStatus.InProgress, LeadStatus.WaitingForCustomer, LeadStatus.Closed],
        [LeadStatus.InProgress] = [LeadStatus.WaitingForCustomer, LeadStatus.Closed],
        [LeadStatus.WaitingForCustomer] = [LeadStatus.InProgress, LeadStatus.Closed],
        [LeadStatus.Closed] = [LeadStatus.InProgress]
    };

    public static IReadOnlyList<LeadStatus> NextSteps(LeadStatus current)
    {
        return Allowed[current];
    }

    public static bool CanMove(LeadStatus current, LeadStatus next)
    {
        return Allowed[current].Contains(next);
    }
}
