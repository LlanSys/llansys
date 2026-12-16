using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Retention;

/// <summary>Retention periods, matching the internal retention schedule (kept outside this repository). Bound from "Retention".</summary>
public sealed class RetentionSettings
{
    public const string SectionName = "Retention";

    /// <summary>Leads with no activity for this many months are deleted, with their activity history.</summary>
    public int LeadMonths { get; set; } = 24;

    /// <summary>Expired or rejected trial requests are deleted this many days after their last status change.</summary>
    public int TrialDays { get; set; } = 90;

    public bool WorkerEnabled { get; set; } = true;
}

/// <summary>
/// Deletes personal data that has passed its retention period. Converted trials and legal acceptance records are
/// kept: acceptances are contract evidence (7 years, retention schedule).
/// </summary>
public sealed class RetentionCleanup(IDbContextFactory<ApplicationDBContext> contextFactory, Microsoft.Extensions.Options.IOptions<RetentionSettings> options, TimeProvider clock)
{
    public async Task<(int Leads, int Trials)> RunAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var leadCutoff = now.AddMonths(-Math.Max(1, settings.LeadMonths));
        var leads = await db.Leads.Where(l => l.UpdatedAt < leadCutoff).ExecuteDeleteAsync(cancellationToken);

        var trialCutoff = now.AddDays(-Math.Max(1, settings.TrialDays));
        var trials = await db.TrialRequests
            .Where(t => (t.Status == TrialStatus.Expired || t.Status == TrialStatus.Rejected)
                && (t.StatusChangedAt ?? t.RequestedAt) < trialCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        return (leads, trials);
    }
}
