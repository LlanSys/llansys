using LlanSys.Web.Domain.Features.Notifications;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Notifications.Common;

/// <summary>
/// Sends due outbox emails one at a time. Each email is saved after its own attempt, so a crash part-way through
/// a batch never re-sends emails that already went out, and a failing provider never blocks the rest for long.
/// </summary>
public sealed class EmailOutboxProcessor(
    IDbContextFactory<ApplicationDBContext> contextFactory,
    IEmailSender sender,
    TimeProvider clock,
    ILogger<EmailOutboxProcessor> logger)
{
    public const int BatchSize = 20;

    /// <returns>How many emails were attempted.</returns>
    public async Task<int> ProcessDueAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = clock.GetUtcNow();

        var due = await db.OutboxEmails
            .Where(e => e.Status == OutboxEmailStatus.Pending && e.NextAttemptAt <= now)
            .OrderBy(e => e.NextAttemptAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var email in due)
        {
            try
            {
                await sender.SendAsync(
                    new EmailMessage(email.ToAddress, email.ToName, email.Subject, email.HtmlBody, email.TextBody, email.ReplyTo),
                    cancellationToken);
                email.MarkSent(sender.ProviderName, clock.GetUtcNow());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                email.MarkAttemptFailed(sender.ProviderName, $"{ex.GetType().Name}: {ex.Message}", clock.GetUtcNow());
                OutboxLog.SendFailed(logger, email.Id, email.Attempts, email.Status == OutboxEmailStatus.Failed, ex);
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another worker or a staff retry changed this email at the same moment; it will be picked up again.
                db.ChangeTracker.Clear();
                return due.Count;
            }
        }

        return due.Count;
    }

    public async Task<bool> RetryAsync(Guid emailId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var email = await db.OutboxEmails.SingleOrDefaultAsync(e => e.Id == emailId, cancellationToken);
        if (email is null || !email.Requeue(clock.GetUtcNow()))
        {
            return false;
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}

internal static partial class OutboxLog
{
    [LoggerMessage(EventId = 6001, Level = LogLevel.Warning, Message = "Email {EmailId} attempt {Attempt} failed; gave up: {GaveUp}")]
    public static partial void SendFailed(ILogger logger, Guid emailId, int attempt, bool gaveUp, Exception exception);
}
