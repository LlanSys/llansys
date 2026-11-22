namespace LlanSys.Web.Domain.Features.Trials;

/// <summary>A prospect's request for a free trial or a sales demo of a LlanSys product.</summary>
public sealed class TrialRequest
{
    private TrialRequest()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    public Guid ProductId
    {
        get; private set;
    }

    public string CompanyName { get; private set; } = string.Empty;
    public string ContactName { get; private set; } = string.Empty;
    public string ContactEmail { get; private set; } = string.Empty;

    public string? ContactPhone
    {
        get; private set;
    }

    public OrganisationSize OrganisationSize
    {
        get; private set;
    }

    public TrialSource Source
    {
        get; private set;
    }

    public string? Notes
    {
        get; private set;
    }

    public TrialStatus Status
    {
        get; private set;
    }

    public DateTimeOffset RequestedAt
    {
        get; private set;
    }

    public uint Version
    {
        get; private set;
    }

    public static TrialRequest Submit(
        Guid productId,
        string companyName,
        string contactName,
        string contactEmail,
        string? contactPhone,
        OrganisationSize size,
        TrialSource source,
        string? notes,
        DateTimeOffset now)
    {
        return new TrialRequest
        {
            Id = Guid.CreateVersion7(),
            ProductId = productId,
            CompanyName = companyName.Trim(),
            ContactName = contactName.Trim(),
            ContactEmail = contactEmail.Trim().ToLowerInvariant(),
            ContactPhone = string.IsNullOrWhiteSpace(contactPhone) ? null : contactPhone.Trim(),
            OrganisationSize = size,
            Source = source,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            Status = TrialStatus.Requested,
            RequestedAt = now
        };
    }

    public DateTimeOffset? StatusChangedAt
    {
        get; private set;
    }

    public string? StatusChangedBy
    {
        get; private set;
    }

    /// <summary>Where the customer signs in to their trial (the product's login page for their account).</summary>
    public string? AccessUrl
    {
        get; private set;
    }

    /// <summary>The account or tenant id in the product, as returned by its provisioning API or typed by staff.</summary>
    public string? ExternalReference
    {
        get; private set;
    }

    public DateTimeOffset? TrialEndsAt
    {
        get; private set;
    }

    /// <summary>The last provisioning API error, shown to staff; cleared on success.</summary>
    public string? ProvisioningError
    {
        get; private set;
    }

    public int ProvisioningAttempts
    {
        get; private set;
    }

    public DateTimeOffset? ReminderSentAt
    {
        get; private set;
    }

    /// <summary>
    /// Moves the request along its pipeline; returns false if the move is not allowed from the current state.
    /// Provisioned is reached only through <see cref="MarkProvisioned"/>, which records where the customer signs in.
    /// </summary>
    public bool TransitionTo(TrialStatus next, string actor, DateTimeOffset now)
    {
        if (next == TrialStatus.Provisioned || !TrialPipeline.CanMove(Status, next))
        {
            return false;
        }

        Status = next;
        StatusChangedAt = now;
        StatusChangedBy = actor;
        return true;
    }

    /// <summary>The trial account exists. Only a qualified free-trial request can be provisioned.</summary>
    public bool MarkProvisioned(string accessUrl, string? externalReference, DateTimeOffset trialEndsAt, string actor, DateTimeOffset now)
    {
        if (Status != TrialStatus.Qualified || Source != TrialSource.Trial || !IsSafeUrl(accessUrl) || trialEndsAt <= now)
        {
            return false;
        }

        AccessUrl = accessUrl;
        ExternalReference = string.IsNullOrWhiteSpace(externalReference) ? null : externalReference.Trim();
        TrialEndsAt = trialEndsAt;
        ProvisioningError = null;
        ReminderSentAt = null;
        Status = TrialStatus.Provisioned;
        StatusChangedAt = now;
        StatusChangedBy = actor;
        return true;
    }

    public void RecordProvisioningAttempt(string? error)
    {
        ProvisioningAttempts++;
        ProvisioningError = error is { Length: > 500 } ? error[..500] : error;
    }

    public bool IsRunning => Status is TrialStatus.Provisioned or TrialStatus.Active;

    public bool NeedsReminder(DateTimeOffset now, TimeSpan before)
    {
        return IsRunning && ReminderSentAt is null && TrialEndsAt is { } ends && ends > now && ends - now <= before;
    }

    public void MarkReminderSent(DateTimeOffset now)
    {
        ReminderSentAt = now;
    }

    /// <summary>Ends a running trial whose end date has passed.</summary>
    public bool ExpireIfDue(DateTimeOffset now)
    {
        if (!IsRunning || TrialEndsAt is not { } ends || ends > now)
        {
            return false;
        }

        Status = TrialStatus.Expired;
        StatusChangedAt = now;
        StatusChangedBy = "system";
        return true;
    }

    /// <summary>Only absolute https links (http for local development hosts) are sent to customers.</summary>
    public static bool IsSafeUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            && url!.Length <= 500;
    }
}

public static class TrialPipeline
{
    private static readonly Dictionary<TrialStatus, TrialStatus[]> Allowed = new()
    {
        [TrialStatus.Requested] = [TrialStatus.Qualified, TrialStatus.Rejected],
        [TrialStatus.Qualified] = [TrialStatus.Provisioned, TrialStatus.Rejected],
        [TrialStatus.Provisioned] = [TrialStatus.Active, TrialStatus.Expired],
        [TrialStatus.Active] = [TrialStatus.Converted, TrialStatus.Expired],
        [TrialStatus.Converted] = [],
        [TrialStatus.Expired] = [TrialStatus.Qualified],
        [TrialStatus.Rejected] = [TrialStatus.Qualified]
    };

    public static IReadOnlyList<TrialStatus> NextSteps(TrialStatus current)
    {
        return Allowed[current];
    }

    public static bool CanMove(TrialStatus current, TrialStatus next)
    {
        return Allowed[current].Contains(next);
    }
}

public enum TrialStatus
{
    Requested = 0,
    Qualified = 1,
    Provisioned = 2,
    Active = 3,
    Converted = 4,
    Expired = 5,
    Rejected = 6
}

public enum TrialSource
{
    Trial = 0,
    Sales = 1
}

public enum OrganisationSize
{
    Solo = 0,
    Small = 1,
    Medium = 2,
    Large = 3
}
