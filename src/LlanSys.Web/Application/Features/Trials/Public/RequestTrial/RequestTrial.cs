using System.Net;
using FluentValidation;
using LlanSys.Web.Application.Features.Notifications.Common;
using LlanSys.Web.Application.Features.Legal.Public.GetLegal;
using LlanSys.Web.Domain.Features.Legal;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Domain.Shared;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using LlanSys.Web.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Trials.Public.RequestTrial;

public sealed class RequestTrialRequest
{
    public string ProductSlug { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string ContactName { get; set; } = string.Empty;
    public string ContactEmail { get; set; } = string.Empty;

    public string? ContactPhone
    {
        get; set;
    }

    public OrganisationSize OrganisationSize { get; set; } = OrganisationSize.Small;

    public TrialSource Source
    {
        get; set;
    }

    public string? Notes
    {
        get; set;
    }

    /// <summary>Agreement to the Terms of use and Privacy notice; required for free trials.</summary>
    public bool AcceptTerms
    {
        get; set;
    }

    /// <summary>Signed "form shown at" stamp from FormGuard.</summary>
    public string? FormToken
    {
        get; set;
    }

    /// <summary>Honeypot: real visitors never see or fill this field.</summary>
    public string? Website
    {
        get; set;
    }
}

public sealed class RequestTrialValidator : AbstractValidator<RequestTrialRequest>
{
    public RequestTrialValidator()
    {
        RuleFor(r => r.ProductSlug).NotEmpty();
        RuleFor(r => r.CompanyName).NotEmpty().WithMessage("Enter your organisation's name.").MaximumLength(150);
        RuleFor(r => r.ContactName).NotEmpty().WithMessage("Enter your name.").MaximumLength(120);
        RuleFor(r => r.ContactEmail).NotEmpty().WithMessage("Enter your email address.").EmailAddress().WithMessage("Enter a valid email address.").MaximumLength(254);
        RuleFor(r => r.ContactPhone).MaximumLength(30).Matches(@"^\+?[0-9 ]{9,15}$").WithMessage("Enter a valid phone number, e.g. 0712 345 678.").When(r => !string.IsNullOrWhiteSpace(r.ContactPhone));
        RuleFor(r => r.OrganisationSize).IsInEnum();
        RuleFor(r => r.Source).IsInEnum();
        RuleFor(r => r.Notes).MaximumLength(1000);
        RuleFor(r => r.AcceptTerms).Equal(true).WithMessage("Tick the box to accept the Terms of use and Privacy notice.")
            .When(r => r.Source == TrialSource.Trial);
    }
}

public sealed record RequestTrialResult(string ProductName, TrialSource Source);

public sealed class RequestTrial(
    IDbContextFactory<ApplicationDBContext> contextFactory,
    IValidator<RequestTrialRequest> validator,
    ICaptchaVerifier captcha,
    FormGuard formGuard,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<RequestTrial> logger)
{
    public async Task<AppResponse<RequestTrialResult>> HandleAsync(
        RequestTrialRequest request,
        string? captchaToken,
        IPAddress? remoteIp,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return AppResponses.Failure<RequestTrialResult>(new("trial.invalid", validation.Errors[0].ErrorMessage));
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var product = await db.Products
            .Where(p => p.Slug == request.ProductSlug && p.Publication == PublicationStatus.Published)
            .Select(p => new { p.Id, p.Name, p.TrialEnabled, p.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (product is null)
        {
            return AppResponses.Failure<RequestTrialResult>(new("trial.product_not_found", "That product could not be found."));
        }

        // Trials only for products that support them; everything else is recorded as a sales / waitlist request.
        var source = product.TrialEnabled && product.Status != ProductStatus.ComingSoon ? request.Source : TrialSource.Sales;

        if (!string.IsNullOrEmpty(request.Website))
        {
            // Honeypot tripped: pretend success without storing anything.
            return AppResponses.Success(new RequestTrialResult(product.Name, source));
        }

        if (formGuard.Check(request.FormToken) != FormGuardResult.Ok)
        {
            return AppResponses.Failure<RequestTrialResult>(new("trial.form_expired", "This form has expired or was sent too quickly. Please send it again."));
        }

        if (!await captcha.VerifyAsync(captchaToken, remoteIp, cancellationToken))
        {
            return AppResponses.Failure<RequestTrialResult>(new("trial.captcha", "Please complete the security check and send again."));
        }

        var now = clock.GetUtcNow();
        var trial = TrialRequest.Submit(
            product.Id,
            request.CompanyName,
            request.ContactName,
            request.ContactEmail,
            request.ContactPhone,
            request.OrganisationSize,
            source,
            request.Notes,
            now);
        db.TrialRequests.Add(trial);
        if (source == TrialSource.Trial)
        {
            await RecordAcceptanceAsync(db, trial, remoteIp, now, cancellationToken);
        }

        QueueEmails(db, trial, product.Name, source, now);

        // The request and its emails are saved together: if mail is down, the emails wait in the outbox.
        await db.SaveChangesAsync(cancellationToken);
        RequestTrialLog.Received(logger, product.Name, source);

        return AppResponses.Success(new RequestTrialResult(product.Name, source));
    }

    /// <summary>Stores which published Terms and Privacy versions the requester accepted, as evidence.</summary>
    private static async Task RecordAcceptanceAsync(ApplicationDBContext db, TrialRequest trial, IPAddress? remoteIp, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var kind in (LegalDocumentKind[])[LegalDocumentKind.Terms, LegalDocumentKind.Privacy])
        {
            var number = await GetLegal.CurrentNumberAsync(db, kind, cancellationToken);
            db.LegalAcceptances.Add(LegalAcceptance.Record(kind, number, trial.ContactEmail, "trial-request", trial.Id, remoteIp?.ToString(), now));
        }
    }

    private void QueueEmails(ApplicationDBContext db, TrialRequest trial, string productName, TrialSource source, DateTimeOffset now)
    {
        var kind = source == TrialSource.Trial ? "free trial" : "sales / waitlist request";
        var staff = configuration["Email:StaffNotificationAddress"];
        var origin = (configuration["PublicSite:PublicOrigin"] ?? string.Empty).TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(staff))
        {
            db.OutboxEmails.Add(EmailTemplates.StaffAlert(
                "trial.staff",
                staff,
                $"New {productName} {kind}: {trial.CompanyName}",
                [
                    ("Product", productName),
                    ("Type", kind),
                    ("Organisation", trial.CompanyName),
                    ("Size", trial.OrganisationSize.ToString()),
                    ("Contact", trial.ContactName),
                    ("Email", trial.ContactEmail),
                    ("Phone", trial.ContactPhone),
                    ("Notes", trial.Notes)
                ],
                $"{origin}/admin/trials",
                trial.ContactEmail,
                now));
        }

        db.OutboxEmails.Add(EmailTemplates.Acknowledgement(
            "trial.ack",
            trial.ContactEmail,
            trial.ContactName,
            source == TrialSource.Trial ? $"Your {productName} free trial request" : $"Thanks for your interest in {productName}",
            $"TR-{trial.Id.ToString("N")[^6..].ToUpperInvariant()}",
            source == TrialSource.Trial
                ? $"We'll set up your {productName} trial and email your sign-in details within one working day."
                : $"A member of our team will contact you within one working day about {productName}.",
            now));
    }
}

internal static partial class RequestTrialLog
{
    [LoggerMessage(EventId = 3001, Level = LogLevel.Information, Message = "Trial request received for {Product} ({Source})")]
    public static partial void Received(ILogger logger, string product, TrialSource source);
}
