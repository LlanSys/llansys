using System.Security.Claims;
using LlanSys.Web.Domain.Features.Staff;
using Microsoft.AspNetCore.Identity;

namespace LlanSys.Web.Infrastructure.Features.Identity;

/// <summary>
/// Creates the staff roles and, when no admin exists yet, the first admin from
/// <c>BootstrapAdmin:Email</c> / <c>BootstrapAdmin:Password</c> (user-secrets or a protected secret store).
/// </summary>
public sealed class BootstrapAdminService(
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles,
    IConfiguration configuration,
    ILogger<BootstrapAdminService> logger)
{
    public async Task EnsureAsync()
    {
        foreach (var (roleName, defaults) in BuiltInRoles.DefaultPermissions)
        {
            var role = await roles.FindByNameAsync(roleName);
            if (role is null)
            {
                role = new IdentityRole(roleName);
                await roles.CreateAsync(role);
            }

            var granted = (await roles.GetClaimsAsync(role)).Where(c => c.Type == StaffPermissions.ClaimType).Select(c => c.Value).ToHashSet();

            // Admin always holds every permission (including ones added in later releases). Other built-in roles
            // get their defaults only when new, so changes made in the admin are kept.
            var missing = roleName == BuiltInRoles.Admin || granted.Count == 0 ? defaults.Except(granted) : [];
            foreach (var permission in missing)
            {
                await roles.AddClaimAsync(role, new Claim(StaffPermissions.ClaimType, permission));
            }
        }

        if ((await users.GetUsersInRoleAsync(StaffRoles.Admin)).Count > 0)
        {
            return;
        }

        var email = configuration["BootstrapAdmin:Email"];
        var password = configuration["BootstrapAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            BootstrapAdminLog.NotConfigured(logger);
            return;
        }

        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, DisplayName = "Administrator", CreatedAt = DateTimeOffset.UtcNow };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Bootstrap admin could not be created: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        await users.AddToRoleAsync(user, StaffRoles.Admin);
        BootstrapAdminLog.Created(logger);
    }
}

internal static partial class BootstrapAdminLog
{
    [LoggerMessage(EventId = 1001, Level = LogLevel.Warning, Message = "No admin exists and BootstrapAdmin settings are missing; admin sign-in is unavailable.")]
    public static partial void NotConfigured(ILogger logger);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Information, Message = "Bootstrap admin account created.")]
    public static partial void Created(ILogger logger);
}
