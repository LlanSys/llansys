namespace LlanSys.Web.Application.Features.Trials.Common;

/// <summary>
/// Trial settings (section <c>Trials</c>). Each product chooses how its trial accounts are created:
/// <c>Manual</c> (staff create the account in the product and paste its sign-in link) or <c>Api</c> (this site calls
/// the product's provisioning endpoint; see ops/integrations/trial-provisioning.md for the contract).
/// </summary>
public sealed class TrialSettings
{
    public const string SectionName = "Trials";
    public const string Manual = "Manual";
    public const string Api = "Api";

    /// <summary>Trial length when a product does not set its own.</summary>
    public int DefaultDays { get; set; } = 14;

    /// <summary>The customer is reminded this many days before the trial ends.</summary>
    public int ReminderDaysBefore { get; set; } = 3;

    /// <summary>Hourly job that sends reminders and expires finished trials.</summary>
    public bool LifecycleWorkerEnabled { get; set; } = true;

    /// <summary>Keyed by product slug (e.g. <c>Trials:Products:llaned:Mode=Api</c>). Products not listed are Manual.</summary>
    public Dictionary<string, ProductProvisioning> Products { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public ProductProvisioning For(string productSlug)
    {
        return Products.TryGetValue(productSlug, out var settings) ? settings : new ProductProvisioning();
    }

    public int DaysFor(string productSlug)
    {
        return For(productSlug).TrialDays ?? DefaultDays;
    }

    public sealed class ProductProvisioning
    {
        public string Mode { get; set; } = Manual;

        /// <summary>The product's provisioning endpoint (https).</summary>
        public string? Endpoint
        {
            get; set;
        }

        /// <summary>Shared secret used to sign requests (HMAC-SHA256); at least 32 characters.</summary>
        public string? Secret
        {
            get; set;
        }

        public int? TrialDays
        {
            get; set;
        }

        public int TimeoutSeconds { get; set; } = 30;

        public bool IsApi => string.Equals(Mode, Api, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>What this site sends to a product's provisioning endpoint.</summary>
public sealed record ProvisionTrialCommand(
    Guid RequestId,
    string Product,
    string OrganisationName,
    string ContactName,
    string ContactEmail,
    string? ContactPhone,
    string OrganisationSize,
    int TrialDays,
    DateTimeOffset TrialEndsAt);

public sealed record ProvisionTrialResult(bool Succeeded, string? AccessUrl, string? ExternalReference, DateTimeOffset? TrialEndsAt, string? Error)
{
    public static ProvisionTrialResult Fail(string error)
    {
        return new(false, null, null, null, error);
    }
}

/// <summary>Calls a product's provisioning API. Implemented in Infrastructure (signed HTTPS request).</summary>
public interface ITrialProvisioner
{
    Task<ProvisionTrialResult> ProvisionAsync(string productSlug, ProvisionTrialCommand command, CancellationToken cancellationToken);
}
