using LlanSys.Web.Application.Features.Staff.Common;
using LlanSys.Web.Domain.Features.Staff;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using Microsoft.AspNetCore.Identity;

namespace LlanSys.Web.Application.Features.Staff.Public.AccountRecovery;

/// <summary>Public account flows: accepting an invitation, forgotten passwords and resetting a password.</summary>
public sealed class AccountRecovery(IServiceScopeFactory scopeFactory, IConfiguration configuration, TimeProvider clock)
{
    /// <summary>Is this a live invitation link? Used to show the form only for valid links.</summary>
    public async Task<string?> InvitedNameAsync(string? userId, string? encodedToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = userId is null ? null : await users.FindByIdAsync(userId);
        var token = StaffTokens.Decode(encodedToken);
        if (user is null || token is null || !user.InvitationPending || !user.IsActive)
        {
            return null;
        }

        return await users.VerifyUserTokenAsync(user, TokenOptions.DefaultProvider, StaffTokens.InvitationPurpose(user), token)
            ? user.DisplayName
            : null;
    }

    public async Task<AppResponse<bool>> AcceptInvitationAsync(string? userId, string? encodedToken, string password, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = userId is null ? null : await users.FindByIdAsync(userId);
        var token = StaffTokens.Decode(encodedToken);

        // One message for every failure, so the link can't be used to probe which accounts exist.
        const string invalid = "This invitation link is invalid or has expired. Ask an administrator to send a new one.";
        if (user is null || token is null || !user.InvitationPending || !user.IsActive
            || !await users.VerifyUserTokenAsync(user, TokenOptions.DefaultProvider, StaffTokens.InvitationPurpose(user), token))
        {
            return AppResponses.Failure<bool>(new("account.invalid_link", invalid));
        }

        var added = await users.AddPasswordAsync(user, password);
        if (!added.Succeeded)
        {
            return AppResponses.Failure<bool>(new("account.password", string.Join(" ", added.Errors.Select(e => e.Description))));
        }

        user.EmailConfirmed = true;
        user.InvitationPending = false;
        await users.UpdateAsync(user);

        // Invalidates the invitation link so it can't be used again.
        await users.UpdateSecurityStampAsync(user);
        await AuditAsync(scope, user.Email!, user.Email!, "Invitation accepted", cancellationToken);
        return AppResponses.Success(true, "Your account is ready. Sign in to set up two-factor sign-in.");
    }

    /// <summary>Always reports success, whether or not the email belongs to a staff account.</summary>
    public async Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null || !user.IsActive || user.InvitationPending)
        {
            return;
        }

        var link = await StaffTokens.PasswordResetLinkAsync(users, user, StaffRules.Origin(configuration));
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDBContext>();
        db.OutboxEmails.Add(StaffAccountEmails.PasswordReset(user.Email!, user.DisplayName, link, clock.GetUtcNow()));
        db.StaffChanges.Add(StaffChange.Record(user.Email!, user.Email!, "Password reset requested", null, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AppResponse<bool>> ResetPasswordAsync(string? userId, string? encodedToken, string password, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = userId is null ? null : await users.FindByIdAsync(userId);
        var token = StaffTokens.Decode(encodedToken);
        if (user is null || token is null || !user.IsActive)
        {
            return AppResponses.Failure<bool>(new("account.invalid_link", "This reset link is invalid or has expired. Request a new one."));
        }

        var reset = await users.ResetPasswordAsync(user, token, password);
        if (!reset.Succeeded)
        {
            var invalidToken = reset.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken));
            return AppResponses.Failure<bool>(new(
                invalidToken ? "account.invalid_link" : "account.password",
                invalidToken ? "This reset link is invalid or has expired. Request a new one." : string.Join(" ", reset.Errors.Select(e => e.Description))));
        }

        await AuditAsync(scope, user.Email!, user.Email!, "Password reset", cancellationToken);
        return AppResponses.Success(true, "Password changed. Sign in with your new password.");
    }

    private async Task AuditAsync(AsyncServiceScope scope, string actor, string target, string action, CancellationToken cancellationToken)
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDBContext>();
        db.StaffChanges.Add(StaffChange.Record(actor, target, action, null, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }
}
