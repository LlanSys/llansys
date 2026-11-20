using FluentValidation;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Domain.Shared;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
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
    }
}

public sealed record RequestTrialResult(string ProductName, TrialSource Source);

public sealed class RequestTrial(
    IDbContextFactory<ApplicationDBContext> contextFactory,
    IValidator<RequestTrialRequest> validator,
    TimeProvider clock,
    ILogger<RequestTrial> logger)
{
    public async Task<AppResponse<RequestTrialResult>> HandleAsync(RequestTrialRequest request, CancellationToken cancellationToken)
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

        db.TrialRequests.Add(TrialRequest.Submit(
            product.Id,
            request.CompanyName,
            request.ContactName,
            request.ContactEmail,
            request.ContactPhone,
            request.OrganisationSize,
            source,
            request.Notes,
            clock.GetUtcNow()));

        await db.SaveChangesAsync(cancellationToken);
        RequestTrialLog.Received(logger, product.Name, source);

        return AppResponses.Success(new RequestTrialResult(product.Name, source));
    }
}

internal static partial class RequestTrialLog
{
    [LoggerMessage(EventId = 3001, Level = LogLevel.Information, Message = "Trial request received for {Product} ({Source})")]
    public static partial void Received(ILogger logger, string product, TrialSource source);
}
