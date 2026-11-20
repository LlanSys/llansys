using LlanSys.Web.Domain.Features.Staff;
using LlanSys.Web.Infrastructure.Features.Identity;
using Microsoft.AspNetCore.Identity;

namespace LlanSys.Web.Application.Features.Staff.Common;

/// <summary>Checks shared by the staff operations.</summary>
public static class StaffRules
{
    public static async Task<HashSet<string>> PermissionsOfRolesAsync(RoleManager<IdentityRole> roles, IEnumerable<string> roleNames)
    {
        var permissions = new HashSet<string>();
        foreach (var name in roleNames)
        {
            var role = await roles.FindByNameAsync(name);
            if (role is not null)
            {
                permissions.UnionWith((await roles.GetClaimsAsync(role)).Where(c => c.Type == StaffPermissions.ClaimType).Select(c => c.Value));
            }
        }

        return permissions;
    }

    /// <summary>True if <paramref name="user"/> is the only active Admin left; removing them would lock everyone out.</summary>
    public static async Task<bool> IsLastActiveAdminAsync(UserManager<ApplicationUser> users, ApplicationUser user)
    {
        if (!await users.IsInRoleAsync(user, BuiltInRoles.Admin))
        {
            return false;
        }

        var admins = await users.GetUsersInRoleAsync(BuiltInRoles.Admin);
        return !admins.Any(a => a.Id != user.Id && a.IsActive && !a.InvitationPending);
    }

    public static string Origin(IConfiguration configuration)
    {
        return (configuration["PublicSite:PublicOrigin"] ?? string.Empty).TrimEnd('/');
    }
}
