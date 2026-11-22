using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Trials.Admin.GetTrialRequests;

public sealed record TrialRequestRow(
    Guid Id,
    uint Version,
    string ProductName,
    string ProductSlug,
    string CompanyName,
    string ContactName,
    string ContactEmail,
    string? ContactPhone,
    OrganisationSize OrganisationSize,
    TrialSource Source,
    TrialStatus Status,
    string? Notes,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StatusChangedAt,
    string? StatusChangedBy,
    string? AccessUrl,
    DateTimeOffset? TrialEndsAt,
    string? ProvisioningError);

public sealed class GetTrialRequests(IDbContextFactory<ApplicationDBContext> contextFactory)
{
    public async Task<IReadOnlyList<TrialRequestRow>> HandleAsync(TrialStatus? status, bool openOnly, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var query = db.TrialRequests.AsNoTracking();

        if (status is { } s)
        {
            query = query.Where(t => t.Status == s);
        }
        else if (openOnly)
        {
            query = query.Where(t => t.Status != TrialStatus.Converted && t.Status != TrialStatus.Expired && t.Status != TrialStatus.Rejected);
        }

        return await query
            .OrderByDescending(t => t.RequestedAt)
            .Take(200)
            .Join(
                db.Products,
                t => t.ProductId,
                p => p.Id,
                (t, p) => new TrialRequestRow(
                    t.Id,
                    t.Version,
                    p.Name,
                    p.Slug,
                    t.CompanyName,
                    t.ContactName,
                    t.ContactEmail,
                    t.ContactPhone,
                    t.OrganisationSize,
                    t.Source,
                    t.Status,
                    t.Notes,
                    t.RequestedAt,
                    t.StatusChangedAt,
                    t.StatusChangedBy,
                    t.AccessUrl,
                    t.TrialEndsAt,
                    t.ProvisioningError))
            .ToListAsync(cancellationToken);
    }
}
