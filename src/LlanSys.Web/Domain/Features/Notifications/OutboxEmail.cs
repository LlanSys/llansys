namespace LlanSys.Web.Domain.Features.Notifications;

/// <summary>
/// An email waiting to be sent. Saved in the same transaction as the thing that caused it (a lead, a trial
/// request), so a mail outage never loses a submission: a background worker sends it later, with retries.
/// </summary>
public sealed class OutboxEmail
{
    /// <summary>Wait before each retry; after the last one the email is marked failed for staff to retry.</summary>
    public static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(6)
    ];

    private OutboxEmail()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public string Kind { get; private set; } = string.Empty;

    public string ToAddress { get; private set; } = string.Empty;

    public string? ToName
    {
        get; private set;
    }

    public string Subject { get; private set; } = string.Empty;

    public string HtmlBody { get; private set; } = string.Empty;

    public string TextBody { get; private set; } = string.Empty;

    public string? ReplyTo
    {
        get; private set;
    }

    public OutboxEmailStatus Status
    {
        get; private set;
    }

    public int Attempts
    {
        get; private set;
    }

    public DateTimeOffset NextAttemptAt
    {
        get; private set;
    }

    public string? LastError
    {
        get; private set;
    }

    public string? Provider
    {
        get; private set;
    }

    public DateTimeOffset CreatedAt
    {
        get; private set;
    }

    public DateTimeOffset? SentAt
    {
        get; private set;
    }

    public uint Version
    {
        get; private set;
    }

    public static OutboxEmail Queue(
        string kind,
        string toAddress,
        string? toName,
        string subject,
        string htmlBody,
        string textBody,
        string? replyTo,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        return new OutboxEmail
        {
            Id = Guid.CreateVersion7(),
            Kind = kind,
            ToAddress = toAddress.Trim(),
            ToName = toName,
            Subject = subject,
            HtmlBody = htmlBody,
            TextBody = textBody,
            ReplyTo = replyTo,
            Status = OutboxEmailStatus.Pending,
            NextAttemptAt = now,
            CreatedAt = now
        };
    }

    public void MarkSent(string provider, DateTimeOffset now)
    {
        Attempts++;
        Status = OutboxEmailStatus.Sent;
        Provider = provider;
        SentAt = now;
        LastError = null;
    }

    public void MarkAttemptFailed(string provider, string error, DateTimeOffset now)
    {
        Attempts++;
        Provider = provider;
        LastError = error.Length > 1000 ? error[..1000] : error;

        if (Attempts > RetryDelays.Length)
        {
            Status = OutboxEmailStatus.Failed;
            return;
        }

        NextAttemptAt = now + RetryDelays[Attempts - 1];
    }

    /// <summary>Staff "retry" on a failed email: starts a fresh round of attempts.</summary>
    public bool Requeue(DateTimeOffset now)
    {
        if (Status != OutboxEmailStatus.Failed)
        {
            return false;
        }

        Status = OutboxEmailStatus.Pending;
        Attempts = 0;
        NextAttemptAt = now;
        return true;
    }
}

public enum OutboxEmailStatus
{
    Pending = 0,
    Sent = 1,
    Failed = 2
}
