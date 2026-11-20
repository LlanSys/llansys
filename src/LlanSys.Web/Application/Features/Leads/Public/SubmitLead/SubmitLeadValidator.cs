using System.Globalization;
using FluentValidation;
using LlanSys.Web.Domain.Features.Leads;

namespace LlanSys.Web.Application.Features.Leads.Public.SubmitLead;

public sealed class SubmitLeadValidator : AbstractValidator<SubmitLeadRequest>
{
    public static readonly string[] Priorities = ["Low", "Normal", "High", "Urgent"];
    public static readonly string[] PartnerTypes = ["Reseller", "Integrator", "Referral", "Other"];
    public static readonly string[] RequestKinds = ["Access", "Correction", "Deletion", "Objection", "Other"];
    public static readonly string[] PreferredTimes = ["Morning", "Afternoon", "Any time"];

    public SubmitLeadValidator(TimeProvider clock)
    {
        RuleFor(r => r.Type).IsInEnum();
        RuleFor(r => r.Email).NotEmpty().WithMessage("Enter your email address.")
            .EmailAddress()
            .WithMessage("Enter a valid email address.")
            .MaximumLength(254);
        RuleFor(r => r.Name).NotEmpty().WithMessage("Enter your name.").When(r => r.Type != LeadType.Newsletter);
        RuleFor(r => r.Name).MaximumLength(120);
        RuleFor(r => r.Phone).MaximumLength(30).Matches(@"^\+?[0-9 ]{9,15}$")
            .WithMessage("Enter a valid phone number, e.g. 0712 345 678.")
            .When(r => !string.IsNullOrWhiteSpace(r.Phone));
        RuleFor(r => r.Organisation).MaximumLength(150);
        RuleFor(r => r.Subject).MaximumLength(200);
        RuleFor(r => r.Message).MaximumLength(4000);

        When(
            r => r.Type == LeadType.Enquiry,
            () =>
                RuleFor(r => r.Message).NotEmpty().WithMessage("Tell us how we can help."));

        When(
            r => r.Type == LeadType.Support,
            () =>
            {
                RuleFor(r => r.ProductSlug).NotEmpty().WithMessage("Choose the product you need help with.");
                RuleFor(r => r.Subject).NotEmpty().WithMessage("Give your request a short title.");
                RuleFor(r => r.Message).NotEmpty().WithMessage("Describe the problem.");
                RuleFor(r => r.Priority).Must(p => Priorities.Contains(p)).WithMessage("Choose a priority.");
            });

        When(
            r => r.Type == LeadType.Partnership,
            () =>
            {
                RuleFor(r => r.Organisation).NotEmpty().WithMessage("Enter your organisation's name.");
                RuleFor(r => r.PartnerType).Must(p => PartnerTypes.Contains(p)).WithMessage("Choose a partnership type.");
                RuleFor(r => r.Message).NotEmpty().WithMessage("Tell us about the partnership you have in mind.");
            });

        When(
            r => r.Type == LeadType.Demo,
            () =>
            {
                RuleFor(r => r.ProductSlug).NotEmpty().WithMessage("Choose a product to see.");
                RuleFor(r => r.Organisation).NotEmpty().WithMessage("Enter your organisation's name.");
                RuleFor(r => r.PreferredDate)
                    .Must(d => DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                        && date >= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
                    .WithMessage("Choose a date from today onwards.")
                    .When(r => !string.IsNullOrWhiteSpace(r.PreferredDate));
                RuleFor(r => r.PreferredTime).Must(t => PreferredTimes.Contains(t))
                    .When(r => !string.IsNullOrWhiteSpace(r.PreferredTime));
            });

        When(
            r => r.Type == LeadType.Newsletter,
            () =>
                RuleFor(r => r.MarketingConsent).Equal(true).WithMessage("Tick the box to agree to receive updates."));

        When(
            r => r.Type == LeadType.PrivacyRequest,
            () =>
            {
                RuleFor(r => r.RequestKind).Must(k => RequestKinds.Contains(k)).WithMessage("Choose what you would like us to do.");
                RuleFor(r => r.ConfirmsIdentity).Equal(true)
                    .WithMessage("Confirm the information is about you, or that you are authorised to ask.");
            });
    }
}
