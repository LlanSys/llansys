using LlanSys.Web.Application.Features.Staff.Common;
using LlanSys.Web.Domain.Features.Staff;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using Microsoft.AspNetCore.Identity;

namespace LlanSys.Web.Application.Features.Staff.Admin.ChangeStaffAccess;

/// <summary>
/// Changes to an existing staff account. Every change that reduces access also rotates the security stamp,
/// so open sessions end within the revalidation interval (5 minutes).
/// </summary>
public sealed class ChangeStaffAccess(IServiceScopeFactory scopeFactory, IConfiguration configuration, TimeProvider clock)
{
    public Task<AppResponse<bool>> SetRolesAsync(string userId, IReadOnlyList<string> newRoles, StaffActor actor, CancellationToken cancellationToken)
    {
        return RunAsync(
            userId,
            actor,
            async ctx =>
            {
                if (newRoles.Count == 0)
                {
                    return "Choose at least one role. To remove all access, deactivate the account.";
                }

                var current = await ctx.Users.GetRolesAsync(ctx.User);
                var added = newRoles.Except(current).ToList();
                var removed = current.Except(newRoles).ToList();

                foreach (var role in added)
                {
                    if (!await ctx.Roles.RoleExistsAsync(role))
                    {
                        return $"The role \"{role}\" no longer exists.";
                    }
                }

                if (!actor.CanDelegate(await StaffRules.PermissionsOfRolesAsync(ctx.Roles, added.Concat(removed))))
                {
                    return "You can only give or remove roles whose permissions you hold yourself.";
                }

                if (removed.Contains(BuiltInRoles.Admin) && await StaffRules.IsLastActiveAdminAsync(ctx.Users, ctx.User))
                {
                    return "This is the last active Admin. Make someone else an Admin first.";
                }

                Check(await ctx.Users.AddToRolesAsync(ctx.User, added));
                Check(await ctx.Users.RemoveFromRolesAsync(ctx.User, removed));
                Check(await ctx.Users.UpdateSecurityStampAsync(ctx.User));
                ctx.Audit("Roles changed", $"Now: {string.Join(", ", newRoles)}");
                return null;
            },
            cancellationToken);
    }

    public Task<AppResponse<bool>> DeactivateAsync(string userId, string reason, StaffActor actor, CancellationToken cancellationToken)
    {
        return RunAsync(
            userId,
            actor,
            async ctx =>
            {
                if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
                {
                    return "Give a short reason (up to 500 characters); it is kept in the change history.";
                }

                if (ctx.User.Id == actor.UserId)
                {
                    return "You can't deactivate your own account.";
                }

                if (await StaffRules.IsLastActiveAdminAsync(ctx.Users, ctx.User))
                {
                    return "This is the last active Admin. Make someone else an Admin first.";
                }

                ctx.User.IsActive = false;
                ctx.User.DeactivatedAt = ctx.Now;
                ctx.User.DeactivationReason = reason.Trim();
                Check(await ctx.Users.SetLockoutEnabledAsync(ctx.User, true));
                Check(await ctx.Users.SetLockoutEndDateAsync(ctx.User, DateTimeOffset.MaxValue));

                // New stamp: existing cookies and open admin pages are signed out at the next check.
                Check(await ctx.Users.UpdateSecurityStampAsync(ctx.User));
                ctx.Audit("Deactivated", reason);
                return null;
            },
            cancellationToken);
    }

    public Task<AppResponse<bool>> ReactivateAsync(string userId, StaffActor actor, CancellationToken cancellationToken)
    {
        return RunAsync(
            userId,
            actor,
            async ctx =>
            {
                ctx.User.IsActive = true;
                ctx.User.DeactivatedAt = null;
                ctx.User.DeactivationReason = null;
                Check(await ctx.Users.SetLockoutEndDateAsync(ctx.User, null));
                Check(await ctx.Users.ResetAccessFailedCountAsync(ctx.User));
                Check(await ctx.Users.UpdateAsync(ctx.User));
                ctx.Audit("Reactivated", null);
                return null;
            },
            cancellationToken);
    }

    /// <summary>For a lost phone: the person signs in with their password and sets up a new authenticator.</summary>
    public Task<AppResponse<bool>> ResetTwoFactorAsync(string userId, StaffActor actor, CancellationToken cancellationToken)
    {
        return RunAsync(
            userId,
            actor,
            async ctx =>
            {
                Check(await ctx.Users.SetTwoFactorEnabledAsync(ctx.User, false));
                Check(await ctx.Users.ResetAuthenticatorKeyAsync(ctx.User));
                Check(await ctx.Users.UpdateSecurityStampAsync(ctx.User));
                ctx.Audit("Two-factor reset", "Must set up an authenticator at next sign-in");
                return null;
            },
            cancellationToken);
    }

    public Task<AppResponse<bool>> ResendInvitationAsync(string userId, StaffActor actor, CancellationToken cancellationToken)
    {
        return RunAsync(
            userId,
            actor,
            async ctx =>
            {
                if (!ctx.User.InvitationPending)
                {
                    return "This person has already accepted their invitation.";
                }

                // New stamp first: earlier invitation links stop working.
                Check(await ctx.Users.UpdateSecurityStampAsync(ctx.User));
                var link = await StaffTokens.InvitationLinkAsync(ctx.Users, ctx.User, StaffRules.Origin(configuration));
                ctx.Db.OutboxEmails.Add(StaffAccountEmails.Invitation(ctx.User.Email!, ctx.User.DisplayName, actor.Email, link, ctx.Now));
                ctx.Audit("Invitation resent", null);
                return null;
            },
            cancellationToken);
    }

    public Task<AppResponse<bool>> SendPasswordResetAsync(string userId, StaffActor actor, CancellationToken cancellationToken)
    {
        return RunAsync(
            userId,
            actor,
            async ctx =>
            {
                if (ctx.User.InvitationPending || !ctx.User.IsActive)
                {
                    return "Only active accounts that have accepted their invitation can reset a password.";
                }

                var link = await StaffTokens.PasswordResetLinkAsync(ctx.Users, ctx.User, StaffRules.Origin(configuration));
                ctx.Db.OutboxEmails.Add(StaffAccountEmails.PasswordReset(ctx.User.Email!, ctx.User.DisplayName, link, ctx.Now));
                ctx.Audit("Password reset email sent", null);
                return null;
            },
            cancellationToken);
    }

    /// <param name="change">Returns an error message, or null when the change succeeded.</param>
    private async Task<AppResponse<bool>> RunAsync(string userId, StaffActor actor, Func<Context, Task<string?>> change, CancellationToken cancellationToken)
    {
        if (!actor.Has(StaffPermissions.StaffManage))
        {
            return AppResponses.Failure<bool>(new("staff.forbidden", "You don't have permission to change staff accounts."));
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return AppResponses.Failure<bool>(new("staff.not_found", "This staff account no longer exists."));
        }

        // Nobody may change an account that holds more access than they do (e.g. an Admin's, unless you are one).
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!actor.CanDelegate(await StaffRules.PermissionsOfRolesAsync(roles, await users.GetRolesAsync(user))))
        {
            return AppResponses.Failure<bool>(new("staff.delegation", "This account has access you don't hold, so you can't change it."));
        }

        var ctx = new Context(users, roles, scope.ServiceProvider.GetRequiredService<ApplicationDBContext>(), user, actor, clock.GetUtcNow());
        string? problem;
        try
        {
            problem = await change(ctx);
        }
        catch (StaffChangeFailedException ex)
        {
            problem = ex.Message;
        }

        if (problem is not null)
        {
            return AppResponses.Failure<bool>(new("staff.rejected", problem));
        }

        await ctx.Db.SaveChangesAsync(cancellationToken);
        return AppResponses.Success(true, "Saved.");
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new StaffChangeFailedException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }

    private sealed record Context(
        UserManager<ApplicationUser> Users,
        RoleManager<IdentityRole> Roles,
        ApplicationDBContext Db,
        ApplicationUser User,
        StaffActor Actor,
        DateTimeOffset Now)
    {
        public void Audit(string action, string? detail)
        {
            Db.StaffChanges.Add(StaffChange.Record(Actor.Email, User.Email!, action, detail, Now));
        }
    }

    private sealed class StaffChangeFailedException(string message) : Exception(message);
}
