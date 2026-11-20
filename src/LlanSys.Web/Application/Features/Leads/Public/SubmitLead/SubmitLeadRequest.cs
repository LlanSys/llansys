using LlanSys.Web.Domain.Features.Leads;

namespace LlanSys.Web.Application.Features.Leads.Public.SubmitLead;

/// <summary>One form model for every public lead form; the validator decides which fields each type needs.</summary>
public sealed class SubmitLeadRequest
{
    public LeadType Type { get; set; } = LeadType.Enquiry;

    public string Name { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? Phone
    {
        get; set;
    }

    public string? Organisation
    {
        get; set;
    }

    public string? ProductSlug
    {
        get; set;
    }

    public string? Subject
    {
        get; set;
    }

    public string? Message
    {
        get; set;
    }

    /// <summary>Support: Low | Normal | High | Urgent.</summary>
    public string? Priority
    {
        get; set;
    }

    /// <summary>Partnership: Reseller | Integrator | Referral | Other.</summary>
    public string? PartnerType
    {
        get; set;
    }

    /// <summary>Demo: preferred date (yyyy-MM-dd) and time of day.</summary>
    public string? PreferredDate
    {
        get; set;
    }

    public string? PreferredTime
    {
        get; set;
    }

    /// <summary>Privacy request: Access | Correction | Deletion | Objection | Other.</summary>
    public string? RequestKind
    {
        get; set;
    }

    /// <summary>Privacy request: the sender confirms the data is theirs or they are authorised.</summary>
    public bool ConfirmsIdentity
    {
        get; set;
    }

    /// <summary>Separate opt-in to product news; required only for the newsletter form.</summary>
    public bool MarketingConsent
    {
        get; set;
    }

    /// <summary>Signed "form shown at" stamp from <see cref="SharedKernel.Security.FormGuard"/>.</summary>
    public string? FormToken
    {
        get; set;
    }

    /// <summary>Honeypot: hidden from people, often filled in by bots.</summary>
    public string? Website
    {
        get; set;
    }
}
