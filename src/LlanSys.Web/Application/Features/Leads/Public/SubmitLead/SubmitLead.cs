using System.Net;
using System.Security.Cryptography;
using FluentValidation;
using LlanSys.Web.Application.Features.Notifications.Common;
using LlanSys.Web.Domain.Features.Leads;
using LlanSys.Web.Domain.Shared;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using LlanSys.Web.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Leads.Public.SubmitLead;

public sealed record SubmitLeadResult(string Reference, LeadType Type);

/// <summary>
/// Accepts a public form: validates, runs bot checks, then saves the lead together with the staff alert and the
/// visitor's acknowledgement in ONE transaction. Emails are sent afterwards by the outbox worker, so a mail
/// outage never loses a submission.
/// </summary>
public sealed class SubmitLead(
    IDbContextFactory<ApplicationDBContext> contextFactory,
    IValidator<SubmitLeadRequest> validator,
    ICaptchaVerifier captcha,
    FormGuard formGuard,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<SubmitLead> logger)
{
    /// <summary>A repeat of the same form from the same address within this window returns the first reference.</summary>
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromMinutes(2);

    public async Task<AppResponse<SubmitLeadResult>> HandleAsync(
        SubmitLeadRequest request,
        string? captchaToken,
        IPAddress? remoteIp,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return AppResponses.Failure<SubmitLeadResult>(new("lead.invalid", validation.Errors[0].ErrorMessage));
        }

        // Bots that fill the hidden field get a convincing "thank you" and nothing is stored or sent.
        if (!string.IsNullOrEmpty(request.Website))
        {
            SubmitLeadLog.Blocked(logger, "honeypot");
            return AppResponses.Success(new SubmitLeadResult(NewReference(), request.Type));
        }

        var guard = formGuard.Check(request.FormToken);
        if (guard != FormGuardResult.Ok)
        {
            SubmitLeadLog.GuardRejected(logger, guard);
            return AppResponses.Failure<SubmitLeadResult>(new(
                "lead.form_expired",
                guard == FormGuardResult.TooFast
                    ? "That was quicker than we expected. Please check your details and send again."
                    : "This form has expired. Please send it again."));
        }

        if (!await captcha.VerifyAsync(captchaToken, remoteIp, cancellationToken))
        {
            return AppResponses.Failure<SubmitLeadResult>(new("lead.captcha", "Please complete the security check and send again."));
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = clock.GetUtcNow();

        string? productName = null;
        if (!string.IsNullOrWhiteSpace(request.ProductSlug))
        {
            productName = await db.Products
                .Where(p => p.Slug == request.ProductSlug && p.Publication == PublicationStatus.Published)
                .Select(p => p.Name)
                .SingleOrDefaultAsync(cancellationToken);
            if (productName is null)
            {
                return AppResponses.Failure<SubmitLeadResult>(new("lead.product", "Choose a product from the list."));
            }
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var since = now - DuplicateWindow;
        var duplicate = await db.Leads
            .Where(l => l.Email == email && l.Type == request.Type && l.ReceivedAt >= since)
            .Select(l => l.Reference)
            .FirstOrDefaultAsync(cancellationToken);
        if (duplicate is not null)
        {
            return AppResponses.Success(new SubmitLeadResult(duplicate, request.Type));
        }

        var lead = Lead.Receive(
            request.Type,
            NewReference(),
            request.Name,
            email,
            request.Phone,
            request.Organisation,
            request.ProductSlug,
            request.Subject,
            request.Message,
            Details(request),
            request.MarketingConsent,
            formGuard.HashIp(remoteIp),
            now);

        db.Leads.Add(lead);
        QueueEmails(db, lead, productName, now);
        await db.SaveChangesAsync(cancellationToken);

        SubmitLeadLog.Received(logger, lead.Type, lead.Reference);
        return AppResponses.Success(new SubmitLeadResult(lead.Reference, lead.Type));
    }

    private void QueueEmails(ApplicationDBContext db, Lead lead, string? productName, DateTimeOffset now)
    {
        var staff = configuration["Email:StaffNotificationAddress"];
        var origin = (configuration["PublicSite:PublicOrigin"] ?? string.Empty).TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(staff))
        {
            db.OutboxEmails.Add(EmailTemplates.StaffAlert(
                $"lead.{lead.Type}.staff",
                staff,
                $"New {Label(lead.Type).ToLowerInvariant()}: {lead.Reference}",
                [
                    ("Reference", lead.Reference),
                    ("Name", lead.Name),
                    ("Email", lead.Email),
                    ("Phone", lead.Phone),
                    ("Organisation", lead.Organisation),
                    ("Product", productName),
                    ("Subject", lead.Subject),
                    ("Message", lead.Message),
                    .. lead.Details.Select(d => (d.Key, (string?)d.Value)),
                    ("Product news opt-in", lead.MarketingConsent ? "Yes" : null)
                ],
                $"{origin}/admin/leads/{lead.Id}",
                lead.Email,
                now));
        }

        var (subject, line) = lead.Type switch
        {
            LeadType.Support => (
                $"We've received your support request ({lead.Reference})",
                "Thanks for letting us know. Our support team will look at your request and reply by email."),
            LeadType.Newsletter => (
                "You're on the LlanSys update list",
                "You'll hear from us when there is product news worth sharing. Every email has an unsubscribe link."),
            LeadType.PrivacyRequest => (
                $"We've received your privacy request ({lead.Reference})",
                "We will verify your identity before acting on it, and reply within the time the law allows."),
            LeadType.Demo => (
                $"Your LlanSys demo request ({lead.Reference})",
                "Thanks for your interest. We'll contact you to confirm a time for your demo."),
            _ => (
                $"Thanks for contacting LlanSys ({lead.Reference})",
                "We've received your message and a member of our team will reply within one working day.")
        };

        db.OutboxEmails.Add(EmailTemplates.Acknowledgement($"lead.{lead.Type}.ack", lead.Email, lead.Name, subject, lead.Reference, line, now));
    }

    public static string Label(LeadType type)
    {
        return type switch
        {
            LeadType.Support => "Support request",
            LeadType.Partnership => "Partnership enquiry",
            LeadType.Demo => "Demo request",
            LeadType.Newsletter => "Newsletter sign-up",
            LeadType.PrivacyRequest => "Privacy request",
            _ => "Enquiry"
        };
    }

    private static Dictionary<string, string> Details(SubmitLeadRequest r)
    {
        var details = new Dictionary<string, string>();
        void Add(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                details[key] = value;
            }
        }

        Add("Priority", r.Type == LeadType.Support ? r.Priority : null);
        Add("Partner type", r.Type == LeadType.Partnership ? r.PartnerType : null);
        Add("Preferred date", r.Type == LeadType.Demo ? r.PreferredDate : null);
        Add("Preferred time", r.Type == LeadType.Demo ? r.PreferredTime : null);
        Add("Request", r.Type == LeadType.PrivacyRequest ? r.RequestKind : null);
        return details;
    }

    /// <summary>LS-yyMM-XXXXX with an unambiguous alphabet (no 0/O, 1/I).</summary>
    private string NewReference()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        Span<char> code = stackalloc char[5];
        for (var i = 0; i < code.Length; i++)
        {
            code[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        }

        return $"LS-{clock.GetUtcNow():yyMM}-{code}";
    }
}

internal static partial class SubmitLeadLog
{
    [LoggerMessage(EventId = 3101, Level = LogLevel.Information, Message = "{Type} received: {Reference}")]
    public static partial void Received(ILogger logger, LeadType type, string reference);

    [LoggerMessage(EventId = 3102, Level = LogLevel.Information, Message = "Form submission blocked: {Reason}")]
    public static partial void Blocked(ILogger logger, string reason);

    [LoggerMessage(EventId = 3103, Level = LogLevel.Information, Message = "Form submission blocked by form guard: {Result}")]
    public static partial void GuardRejected(ILogger logger, FormGuardResult result);
}
