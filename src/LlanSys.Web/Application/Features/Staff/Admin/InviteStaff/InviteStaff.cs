using System.Net.Mail;
using LlanSys.Web.Application.Features.Staff.Common;
using LlanSys.Web.Domain.Features.Staff;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using Microsoft.AspNetCore.Identity;

namespace LlanSys.Web.Application.Features.Staff.Admin.InviteStaff;

public sealed record InviteStaffRequest(string Email, string DisplayName, IReadOnlyList<string> Roles);

/// <summary>
/// Creates a staff account without a password and emails a single-use invitation link. The person sets their own
/// password, then must set up two-factor sign-in before reaching the admin.
/// </summary>
public sealed class InviteStaff(IServiceScopeFactory scopeFactory, IConfiguration configuration, TimeProvider clock)
{
    public async Task<AppResponse<string>> HandleAsync(InviteStaffRequest request, StaffActor actor, CancellationToken cancellationToken)
    {
        if (!actor.Has(StaffPermissions.StaffManage))
        {
            return Fail("staff.forbidden", "You don't have permission to invite staff.");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        if (!MailAddress.TryCreate(email, out _) || email.Length > 254)
        {
            return Fail("staff.email", "Enter a valid email address.");
        }

        if (string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Length > 120)
        {
            return Fail("staff.name", "Enter the person's name (up to 120 characters).");
        }

        if (request.Roles.Count == 0)
        {
            return Fail("staff.roles", "Choose at least one role.");
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDBContext>();

        foreach (var role in request.Roles)
        {
            if (!await roles.RoleExistsAsync(role))
            {
                return Fail("staff.roles", $"The role \"{role}\" no longer exists.");
            }
        }

        if (!actor.CanDelegate(await StaffRules.PermissionsOfRolesAsync(roles, request.Roles)))
        {
            return Fail("staff.delegation", "You can only give roles whose permissions you hold yourself.");
        }

        if (await users.FindByEmailAsync(email) is { } existing)
        {
            return Fail(
                "staff.exists",
                existing.InvitationPending
                    ? "This person has already been invited. Open their account to resend the invitation."
                    : "A staff account with this email already exists.");
        }

        var now = clock.GetUtcNow();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            DisplayName = request.DisplayName.Trim(),
            EmailConfirmed = false,
            InvitationPending = true,
            CreatedAt = now,
            LockoutEnabled = true
        };

        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
        {
            return Fail("staff.create", string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        var added = await users.AddToRolesAsync(user, request.Roles);
        if (!added.Succeeded)
        {
            await users.DeleteAsync(user);
            return Fail("staff.roles", string.Join(" ", added.Errors.Select(e => e.Description)));
        }

        var link = await StaffTokens.InvitationLinkAsync(users, user, StaffRules.Origin(configuration));
        db.OutboxEmails.Add(StaffAccountEmails.Invitation(email, user.DisplayName, actor.Email, link, now));
        db.StaffChanges.Add(StaffChange.Record(actor.Email, email, "Invited", $"Roles: {string.Join(", ", request.Roles)}", now));
        await db.SaveChangesAsync(cancellationToken);

        return AppResponses.Success(user.Id, $"Invitation sent to {email}.");
    }

    private static AppResponse<string> Fail(string code, string message)
    {
        return AppResponses.Failure<string>(new(code, message));
    }
}
