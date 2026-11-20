namespace LlanSys.Web.Domain.Features.Staff;

/// <summary>Append-only record of a change to a staff account or role: who did what, to whom, when, and why.</summary>
public sealed class StaffChange
{
    private StaffChange()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public string Actor { get; private set; } = string.Empty;

    /// <summary>The staff email or role name the change was made to.</summary>
    public string Target { get; private set; } = string.Empty;

    public string Action { get; private set; } = string.Empty;

    public string? Detail
    {
        get; private set;
    }

    public DateTimeOffset At
    {
        get; private set;
    }

    public static StaffChange Record(string actor, string target, string action, string? detail, DateTimeOffset at)
    {
        return new StaffChange
        {
            Id = Guid.CreateVersion7(),
            Actor = actor,
            Target = target,
            Action = action,
            Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim(),
            At = at
        };
    }
}
