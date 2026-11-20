namespace LlanSys.Web.Application.Features.Notifications.Common;

/// <summary>Sends one email through the configured provider. Throws on failure so the outbox can retry.</summary>
public interface IEmailSender
{
    string ProviderName
    {
        get;
    }

    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

public sealed record EmailMessage(
    string ToAddress,
    string? ToName,
    string Subject,
    string HtmlBody,
    string TextBody,
    string? ReplyTo);
