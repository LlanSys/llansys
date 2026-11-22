using System.Globalization;
using LlanSys.Web.Application.Features.Notifications.Common;
using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LlanSys.Web.Application.Features.Trials.Common;

/// <summary>
/// Runs hourly: reminds customers a few days before their trial ends, and expires trials whose end date has passed
/// (telling the customer how to continue). Each trial is saved with its email, so nothing is sent twice.
/// </summary>
public sealed class TrialLifecycle(IDbContextFactory<ApplicationDBContext> contextFactory, IOptions<TrialSettings> options, TimeProvider clock, IConfiguration configuration)
{
    public async Task<(int Reminded, int Expired)> RunAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var before = TimeSpan.FromDays(Math.Max(0, options.Value.ReminderDaysBefore));
        var origin = (configuration["PublicSite:PublicOrigin"] ?? string.Empty).TrimEnd('/');

        var running = await db.TrialRequests
            .Where(t => (t.Status == TrialStatus.Provisioned || t.Status == TrialStatus.Active) && t.TrialEndsAt != null && t.TrialEndsAt <= now + before)
            .Join(db.Products, t => t.ProductId, p => p.Id, (t, p) => new { Trial = t, p.Name, p.Slug })
            .ToListAsync(cancellationToken);

        int reminded = 0, expired = 0;
        foreach (var row in running)
        {
            var trial = row.Trial;
            if (trial.ExpireIfDue(now))
            {
                db.OutboxEmails.Add(EmailTemplates.CustomerAction(
                    "trial.ended",
                    trial.ContactEmail,
                    trial.ContactName,
                    $"Your {row.Name} trial has ended",
                    [
                        $"Your free {row.Name} trial for {trial.CompanyName} has ended.",
                        $"To keep using {row.Name}, talk to us and we'll move your account to a paid plan (your trial data is kept for a short time)."
                    ],
                    "Talk to us",
                    $"{origin}/book-demo?product={row.Slug}",
                    now));
                expired++;
            }
            else if (trial.NeedsReminder(now, before))
            {
                trial.MarkReminderSent(now);
                db.OutboxEmails.Add(EmailTemplates.CustomerAction(
                    "trial.ending",
                    trial.ContactEmail,
                    trial.ContactName,
                    $"Your {row.Name} trial ends on {trial.TrialEndsAt!.Value.ToString("d MMMM", CultureInfo.InvariantCulture)}",
                    [
                        $"Your free {row.Name} trial for {trial.CompanyName} ends on {trial.TrialEndsAt.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}.",
                        "Reply to this email or use the button below if you'd like to continue, or need more time to decide."
                    ],
                    "Talk to us",
                    $"{origin}/book-demo?product={row.Slug}",
                    now));
                reminded++;
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A staff member changed one of these at the same moment; the next run picks it up.
            return (0, 0);
        }

        return (reminded, expired);
    }
}
