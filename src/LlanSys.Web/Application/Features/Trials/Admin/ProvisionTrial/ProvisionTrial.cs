using System.Globalization;
using LlanSys.Web.Application.Features.Notifications.Common;
using LlanSys.Web.Application.Features.Trials.Common;
using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LlanSys.Web.Application.Features.Trials.Admin.ProvisionTrial;

public sealed record ManualProvisionRequest(Guid TrialRequestId, uint Version, string AccessUrl, int TrialDays, string? ExternalReference);

/// <summary>
/// Creates the customer's trial account for a qualified free-trial request, either from details staff entered
/// (Manual) or by calling the product's provisioning API (Api), then emails the customer their sign-in link.
/// The status change and the email are saved together, so the customer is never told about an account that was
/// not recorded (and vice versa).
/// </summary>
public sealed class ProvisionTrial(
    IDbContextFactory<ApplicationDBContext> contextFactory,
    ITrialProvisioner provisioner,
    IOptions<TrialSettings> options,
    TimeProvider clock)
{
    public bool UsesApi(string productSlug)
    {
        return options.Value.For(productSlug).IsApi;
    }

    public int DefaultDays(string productSlug)
    {
        return options.Value.DaysFor(productSlug);
    }

    public async Task<AppResponse<bool>> ManualAsync(ManualProvisionRequest request, string actor, CancellationToken cancellationToken)
    {
        if (!TrialRequest.IsSafeUrl(request.AccessUrl?.Trim()))
        {
            return Fail("trial.access_url", "Enter the full https:// sign-in link for the customer's account.");
        }

        if (request.TrialDays is < 1 or > 90)
        {
            return Fail("trial.days", "Choose a trial length between 1 and 90 days.");
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var loaded = await LoadAsync(db, request.TrialRequestId, request.Version, cancellationToken);
        if (loaded.Error is not null)
        {
            return loaded.Error;
        }

        var (trial, productName, _) = loaded.Value!.Value;
        var now = clock.GetUtcNow();
        if (!trial.MarkProvisioned(request.AccessUrl!.Trim(), request.ExternalReference, now.AddDays(request.TrialDays), actor, now))
        {
            return Fail("trial.not_ready", "Only qualified free-trial requests can be provisioned.");
        }

        return await SaveWithEmailAsync(db, trial, productName, now, cancellationToken);
    }

    public async Task<AppResponse<bool>> ViaApiAsync(Guid trialRequestId, uint version, string actor, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var loaded = await LoadAsync(db, trialRequestId, version, cancellationToken);
        if (loaded.Error is not null)
        {
            return loaded.Error;
        }

        var (trial, productName, productSlug) = loaded.Value!.Value;
        if (trial.Status != TrialStatus.Qualified || trial.Source != TrialSource.Trial)
        {
            return Fail("trial.not_ready", "Only qualified free-trial requests can be provisioned.");
        }

        if (!UsesApi(productSlug))
        {
            return Fail("trial.manual", $"{productName} is provisioned manually: enter the sign-in link instead.");
        }

        var now = clock.GetUtcNow();
        var days = DefaultDays(productSlug);
        var result = await provisioner.ProvisionAsync(
            productSlug,
            new ProvisionTrialCommand(trial.Id, productSlug, trial.CompanyName, trial.ContactName, trial.ContactEmail, trial.ContactPhone, trial.OrganisationSize.ToString(), days, now.AddDays(days)),
            cancellationToken);

        if (!result.Succeeded)
        {
            trial.RecordProvisioningAttempt(result.Error);
            await TrySaveAsync(db, cancellationToken);
            return Fail("trial.provisioning_failed", result.Error ?? "Provisioning failed.");
        }

        trial.RecordProvisioningAttempt(null);
        var endsAt = result.TrialEndsAt is { } returned && returned > now ? returned : now.AddDays(days);
        if (!trial.MarkProvisioned(result.AccessUrl!, result.ExternalReference, endsAt, actor, now))
        {
            return Fail("trial.provisioning_failed", "The product returned an account this site could not record.");
        }

        return await SaveWithEmailAsync(db, trial, productName, now, cancellationToken);
    }

    public static OutboxEmailDraft TrialReadyEmail(TrialRequest trial, string productName)
    {
        return new(
            "trial.ready",
            $"Your {productName} trial is ready",
            [
                $"Your free {productName} trial for {trial.CompanyName} is set up.",
                $"Use the button below to sign in. Your trial runs until {trial.TrialEndsAt!.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}; we'll remind you before it ends.",
                "If you have questions while you try it, just reply to this email."
            ],
            "Sign in to your trial",
            trial.AccessUrl);
    }

    private static async Task<AppResponse<bool>> SaveWithEmailAsync(ApplicationDBContext db, TrialRequest trial, string productName, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var email = TrialReadyEmail(trial, productName);
        db.OutboxEmails.Add(EmailTemplates.CustomerAction(email.Kind, trial.ContactEmail, trial.ContactName, email.Subject, email.Paragraphs, email.ButtonText, email.ButtonUrl, now));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail("trial.conflict", "Someone else updated this request. The list has been refreshed.");
        }

        return AppResponses.Success(true, $"{trial.CompanyName}: trial provisioned until {trial.TrialEndsAt!.Value.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}. The customer has been emailed.");
    }

    private static async Task<(AppResponse<bool>? Error, (TrialRequest Trial, string ProductName, string ProductSlug)? Value)> LoadAsync(ApplicationDBContext db, Guid id, uint version, CancellationToken cancellationToken)
    {
        var row = await db.TrialRequests.Where(t => t.Id == id)
            .Join(db.Products, t => t.ProductId, p => p.Id, (t, p) => new { Trial = t, p.Name, p.Slug })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return (Fail("trial.not_found", "This request no longer exists."), null);
        }

        db.Entry(row.Trial).Property(t => t.Version).OriginalValue = version;
        return (null, (row.Trial, row.Name, row.Slug));
    }

    private static async Task TrySaveAsync(ApplicationDBContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Only the attempt counter was lost; the error is still shown to staff.
        }
    }

    private static AppResponse<bool> Fail(string code, string message)
    {
        return AppResponses.Failure<bool>(new(code, message));
    }
}

public sealed record OutboxEmailDraft(string Kind, string Subject, IReadOnlyList<string> Paragraphs, string? ButtonText, string? ButtonUrl);
