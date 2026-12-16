using System.Net.Http.Headers;
using System.Net.Http.Json;
using LlanSys.Web.Application.Features.Notifications.Common;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace LlanSys.Web.Infrastructure.Features.Email;

/// <summary>Drops every email. For tests and local work without a mail catcher; refused in Production.</summary>
public sealed class NoOpEmailSender : IEmailSender
{
    public string ProviderName => EmailProviders.NoOp;

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

/// <summary>Any SMTP server: Mailpit locally, a mail host, Zoho, Google Workspace, Microsoft 365.</summary>
public sealed class SmtpEmailSender(IOptions<EmailSettings> options) : IEmailSender
{
    public string ProviderName => EmailProviders.Smtp;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        mime.To.Add(new MailboxAddress(message.ToName ?? string.Empty, message.ToAddress));
        if (!string.IsNullOrWhiteSpace(message.ReplyTo))
        {
            mime.ReplyTo.Add(MailboxAddress.Parse(message.ReplyTo));
        }

        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody }.ToMessageBody();

        var security = settings.Smtp.Security switch
        {
            "None" => SecureSocketOptions.None,
            "SslOnConnect" => SecureSocketOptions.SslOnConnect,
            _ => SecureSocketOptions.StartTls
        };

        using var client = new SmtpClient { Timeout = 30_000 };
        await client.ConnectAsync(settings.Smtp.Host, settings.Smtp.Port, security, cancellationToken);
        if (!string.IsNullOrEmpty(settings.Smtp.Username))
        {
            await client.AuthenticateAsync(settings.Smtp.Username, settings.Smtp.Password ?? string.Empty, cancellationToken);
        }

        await client.SendAsync(mime, cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
    }
}

/// <summary>Resend (resend.com) HTTP API.</summary>
public sealed class ResendEmailSender(HttpClient http, IOptions<EmailSettings> options) : IEmailSender
{
    public string ProviderName => EmailProviders.Resend;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails")
        {
            Content = JsonContent.Create(new Dictionary<string, object?>
            {
                ["from"] = $"{settings.FromName} <{settings.FromAddress}>",
                ["to"] = new[] { message.ToAddress },
                ["subject"] = message.Subject,
                ["html"] = message.HtmlBody,
                ["text"] = message.TextBody,
                ["reply_to"] = message.ReplyTo
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Resend.ApiKey);
        await HttpEmail.SendAsync(http, request, cancellationToken);
    }
}

/// <summary>Twilio SendGrid v3 HTTP API.</summary>
public sealed class SendGridEmailSender(HttpClient http, IOptions<EmailSettings> options) : IEmailSender
{
    public string ProviderName => EmailProviders.SendGrid;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var body = new Dictionary<string, object?>
        {
            ["personalizations"] = new[] { new { to = new[] { new { email = message.ToAddress, name = message.ToName } } } },
            ["from"] = new { email = settings.FromAddress, name = settings.FromName },
            ["subject"] = message.Subject,
            ["content"] = new[]
            {
                new { type = "text/plain", value = message.TextBody },
                new { type = "text/html", value = message.HtmlBody }
            }
        };
        if (!string.IsNullOrWhiteSpace(message.ReplyTo))
        {
            body["reply_to"] = new
            {
                email = message.ReplyTo
            };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.sendgrid.com/v3/mail/send") { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.SendGrid.ApiKey);
        await HttpEmail.SendAsync(http, request, cancellationToken);
    }
}

/// <summary>Brevo (formerly Sendinblue) transactional email HTTP API.</summary>
public sealed class BrevoEmailSender(HttpClient http, IOptions<EmailSettings> options) : IEmailSender
{
    public string ProviderName => EmailProviders.Brevo;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var body = new Dictionary<string, object?>
        {
            ["sender"] = new { name = settings.FromName, email = settings.FromAddress },
            ["to"] = new[] { new { email = message.ToAddress, name = message.ToName ?? message.ToAddress } },
            ["subject"] = message.Subject,
            ["htmlContent"] = message.HtmlBody,
            ["textContent"] = message.TextBody
        };
        if (!string.IsNullOrWhiteSpace(message.ReplyTo))
        {
            body["replyTo"] = new
            {
                email = message.ReplyTo
            };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email") { Content = JsonContent.Create(body) };
        request.Headers.Add("api-key", settings.Brevo.ApiKey);
        await HttpEmail.SendAsync(http, request, cancellationToken);
    }
}

/// <summary>Azure Communication Services Email. Waits for ACS to accept or reject, so failures reach the outbox retries.</summary>
public sealed class AzureCommunicationEmailSender(IOptions<EmailSettings> options) : IEmailSender
{
    private readonly Lazy<Azure.Communication.Email.EmailClient> client = new(() => new Azure.Communication.Email.EmailClient(options.Value.AzureCommunication.ConnectionString));

    public string ProviderName => EmailProviders.AzureCommunication;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var content = new Azure.Communication.Email.EmailContent(message.Subject) { Html = message.HtmlBody, PlainText = message.TextBody };
        var recipients = new Azure.Communication.Email.EmailRecipients([new Azure.Communication.Email.EmailAddress(message.ToAddress, message.ToName)]);
        var email = new Azure.Communication.Email.EmailMessage(settings.FromAddress, recipients, content);
        if (!string.IsNullOrWhiteSpace(message.ReplyTo))
        {
            email.ReplyTo.Add(new Azure.Communication.Email.EmailAddress(message.ReplyTo));
        }

        var operation = await client.Value.SendAsync(Azure.WaitUntil.Completed, email, cancellationToken);
        if (operation.Value.Status != Azure.Communication.Email.EmailSendStatus.Succeeded)
        {
            throw new InvalidOperationException($"Azure Communication Services did not send the email (status {operation.Value.Status}).");
        }
    }
}

/// <summary>Amazon SES v2 with the host's IAM identity. A rejected send throws, so the outbox retries it.</summary>
public sealed class AmazonSesEmailSender(IOptions<EmailSettings> options) : IEmailSender, IDisposable
{
    private readonly Lazy<Amazon.SimpleEmailV2.AmazonSimpleEmailServiceV2Client> client = new(() =>
        new Amazon.SimpleEmailV2.AmazonSimpleEmailServiceV2Client(Amazon.RegionEndpoint.GetBySystemName(options.Value.AmazonSes.Region)));

    public string ProviderName => EmailProviders.AmazonSes;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var request = new Amazon.SimpleEmailV2.Model.SendEmailRequest
        {
            FromEmailAddress = new MailboxAddress(settings.FromName, settings.FromAddress).ToString(),
            Destination = new Amazon.SimpleEmailV2.Model.Destination { ToAddresses = [new MailboxAddress(message.ToName, message.ToAddress).ToString()] },
            Content = new Amazon.SimpleEmailV2.Model.EmailContent
            {
                Simple = new Amazon.SimpleEmailV2.Model.Message
                {
                    Subject = new Amazon.SimpleEmailV2.Model.Content { Data = message.Subject, Charset = "UTF-8" },
                    Body = new Amazon.SimpleEmailV2.Model.Body
                    {
                        Html = new Amazon.SimpleEmailV2.Model.Content { Data = message.HtmlBody, Charset = "UTF-8" },
                        Text = string.IsNullOrEmpty(message.TextBody) ? null : new Amazon.SimpleEmailV2.Model.Content { Data = message.TextBody, Charset = "UTF-8" }
                    }
                }
            },
            ConfigurationSetName = string.IsNullOrWhiteSpace(settings.AmazonSes.ConfigurationSet) ? null : settings.AmazonSes.ConfigurationSet
        };
        if (!string.IsNullOrWhiteSpace(message.ReplyTo))
        {
            request.ReplyToAddresses = [message.ReplyTo];
        }

        await client.Value.SendEmailAsync(request, cancellationToken);
    }

    public void Dispose()
    {
        if (client.IsValueCreated)
        {
            client.Value.Dispose();
        }
    }
}

internal static class HttpEmail
{
    public static async Task SendAsync(HttpClient http, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Email provider returned {(int)response.StatusCode}: {(detail.Length > 300 ? detail[..300] : detail)}",
                null,
                response.StatusCode);
        }
    }
}
