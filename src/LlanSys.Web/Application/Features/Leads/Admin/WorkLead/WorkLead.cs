using LlanSys.Web.Domain.Features.Leads;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Leads.Admin.WorkLead;

public sealed record LeadDetailView(
    Guid Id,
    uint Version,
    string Reference,
    LeadType Type,
    LeadStatus Status,
    LeadOutcome? Outcome,
    string Name,
    string Email,
    string? Phone,
    string? Organisation,
    string? ProductSlug,
    string? Subject,
    string? Message,
    IReadOnlyDictionary<string, string> Details,
    bool MarketingConsent,
    string? AssignedTo,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<LeadActivityView> Activity);

public sealed record LeadActivityView(string Actor, string Action, string? Note, DateTimeOffset At);

/// <summary>Staff operations on one lead. The actor always comes from the server-side principal.</summary>
public sealed class WorkLead(IDbContextFactory<ApplicationDBContext> contextFactory, TimeProvider clock)
{
    public async Task<LeadDetailView?> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var lead = await db.Leads.AsNoTracking().Include(l => l.Activities).SingleOrDefaultAsync(l => l.Id == id, cancellationToken);

        return lead is null ? null : new LeadDetailView(
            lead.Id,
            lead.Version,
            lead.Reference,
            lead.Type,
            lead.Status,
            lead.Outcome,
            lead.Name,
            lead.Email,
            lead.Phone,
            lead.Organisation,
            lead.ProductSlug,
            lead.Subject,
            lead.Message,
            lead.Details,
            lead.MarketingConsent,
            lead.AssignedTo,
            lead.ReceivedAt,
            [.. lead.Activities.OrderByDescending(a => a.At).Select(a => new LeadActivityView(a.Actor, a.Action, a.Note, a.At))]);
    }

    public Task<AppResponse<bool>> AssignAsync(Guid id, uint version, string assignee, string actor, CancellationToken cancellationToken)
    {
        return ChangeAsync(
            id,
            version,
            lead =>
            {
                lead.AssignTo(assignee, actor, clock.GetUtcNow());
                return null;
            },
            cancellationToken);
    }

    public Task<AppResponse<bool>> MoveAsync(Guid id, uint version, LeadStatus next, LeadOutcome? outcome, string? note, string actor, CancellationToken cancellationToken)
    {
        return ChangeAsync(
            id,
            version,
            lead =>
                lead.MoveTo(next, outcome, actor, note, clock.GetUtcNow())
                    ? null
                    : next == LeadStatus.Closed && outcome is null
                        ? "Choose an outcome to close this lead."
                        : $"A {lead.Status} lead cannot move to {next}.",
            cancellationToken);
    }

    public Task<AppResponse<bool>> AddNoteAsync(Guid id, uint version, string note, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Length > 2000)
        {
            return Task.FromResult(AppResponses.Failure<bool>(new("lead.note", "Write a note of up to 2,000 characters.")));
        }

        return ChangeAsync(
            id,
            version,
            lead =>
            {
                lead.AddNote(actor, note, clock.GetUtcNow());
                return null;
            },
            cancellationToken);
    }

    /// <param name="change">Applies the change; returns an error message, or null on success.</param>
    private async Task<AppResponse<bool>> ChangeAsync(Guid id, uint version, Func<Lead, string?> change, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var lead = await db.Leads.Include(l => l.Activities).SingleOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (lead is null)
        {
            return AppResponses.Failure<bool>(new("lead.not_found", "This lead no longer exists."));
        }

        db.Entry(lead).Property(l => l.Version).OriginalValue = version;
        if (change(lead) is { } problem)
        {
            return AppResponses.Failure<bool>(new("lead.rejected", problem));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AppResponses.Failure<bool>(new("lead.conflict", "Someone else updated this lead. The latest version is shown; please try again."));
        }

        return AppResponses.Success(true, "Saved.");
    }
}
