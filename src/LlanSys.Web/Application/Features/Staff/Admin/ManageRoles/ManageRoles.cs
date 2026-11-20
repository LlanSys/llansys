using System.Security.Claims;
using System.Text.RegularExpressions;
using LlanSys.Web.Application.Features.Staff.Common;
using LlanSys.Web.Domain.Features.Staff;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Staff.Admin.ManageRoles;

public sealed record RoleView(string Id, string Name, bool IsBuiltIn, bool IsLocked, IReadOnlyList<string> Permissions, int Members);

/// <summary>Create roles and choose their permissions. The Admin role always has every permission and is locked.</summary>
public sealed partial class ManageRoles(IServiceScopeFactory scopeFactory, TimeProvider clock)
{
    public async Task<IReadOnlyList<RoleView>> ListAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDBContext>();

        var roles = await db.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync(cancellationToken);
        var claims = await db.RoleClaims.AsNoTracking().Where(c => c.ClaimType == StaffPermissions.ClaimType).ToListAsync(cancellationToken);
        var members = await db.UserRoles.AsNoTracking().GroupBy(ur => ur.RoleId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);

        return [.. roles.Select(r => new RoleView(
            r.Id,
            r.Name!,
            BuiltInRoles.IsBuiltIn(r.Name!),
            r.Name == BuiltInRoles.Admin,
            [.. claims.Where(c => c.RoleId == r.Id).Select(c => c.ClaimValue!).Order()],
            members.FirstOrDefault(m => m.Key == r.Id)?.Count ?? 0))];
    }

    public async Task<AppResponse<bool>> SaveAsync(string? roleId, string name, IReadOnlyList<string> permissions, StaffActor actor, CancellationToken cancellationToken)
    {
        if (!actor.Has(StaffPermissions.RolesManage))
        {
            return Fail("roles.forbidden", "You don't have permission to manage roles.");
        }

        name = name.Trim();
        if (!RoleName().IsMatch(name))
        {
            return Fail("roles.name", "Use 2–40 letters, numbers, spaces or hyphens for the role name.");
        }

        if (permissions.Count == 0 || permissions.Any(p => !StaffPermissions.IsKnown(p)))
        {
            return Fail("roles.permissions", "Choose at least one permission from the list.");
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDBContext>();

        IdentityRole? role;
        HashSet<string> current = [];
        if (roleId is null)
        {
            if (await roles.RoleExistsAsync(name))
            {
                return Fail("roles.exists", "A role with this name already exists.");
            }

            role = new IdentityRole(name);
            Check(await roles.CreateAsync(role));
        }
        else
        {
            role = await roles.FindByIdAsync(roleId);
            if (role is null)
            {
                return Fail("roles.not_found", "This role no longer exists.");
            }

            if (role.Name == BuiltInRoles.Admin)
            {
                return Fail("roles.locked", "The Admin role always has every permission and can't be changed.");
            }

            current = [.. (await roles.GetClaimsAsync(role)).Where(c => c.Type == StaffPermissions.ClaimType).Select(c => c.Value)];
        }

        var added = permissions.Except(current).ToList();
        var removed = current.Except(permissions).ToList();
        if (!actor.CanDelegate(added.Concat(removed)))
        {
            return Fail("roles.delegation", "You can only grant or remove permissions you hold yourself.");
        }

        foreach (var permission in added)
        {
            Check(await roles.AddClaimAsync(role, new Claim(StaffPermissions.ClaimType, permission)));
        }

        foreach (var permission in removed)
        {
            Check(await roles.RemoveClaimAsync(role, new Claim(StaffPermissions.ClaimType, permission)));
        }

        // Members get their new permissions at their next sign-in check: rotate their stamps so it happens now.
        if (removed.Count > 0 || added.Count > 0)
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var member in await users.GetUsersInRoleAsync(role.Name!))
            {
                await users.UpdateSecurityStampAsync(member);
            }
        }

        db.StaffChanges.Add(StaffChange.Record(
            actor.Email,
            $"Role: {role.Name}",
            roleId is null ? "Role created" : "Role permissions changed",
            string.Join(", ", permissions),
            clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        return AppResponses.Success(true, "Saved.");
    }

    public async Task<AppResponse<bool>> DeleteAsync(string roleId, StaffActor actor, CancellationToken cancellationToken)
    {
        if (!actor.Has(StaffPermissions.RolesManage))
        {
            return Fail("roles.forbidden", "You don't have permission to manage roles.");
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var role = await roles.FindByIdAsync(roleId);
        if (role is null)
        {
            return Fail("roles.not_found", "This role no longer exists.");
        }

        if (BuiltInRoles.IsBuiltIn(role.Name!))
        {
            return Fail("roles.locked", "Built-in roles can't be deleted.");
        }

        if ((await users.GetUsersInRoleAsync(role.Name!)).Count > 0)
        {
            return Fail("roles.in_use", "Move everyone out of this role before deleting it.");
        }

        Check(await roles.DeleteAsync(role));
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDBContext>();
        db.StaffChanges.Add(StaffChange.Record(actor.Email, $"Role: {role.Name}", "Role deleted", null, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        return AppResponses.Success(true, "Role deleted.");
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }

    private static AppResponse<bool> Fail(string code, string message)
    {
        return AppResponses.Failure<bool>(new(code, message));
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 \-]{1,39}$")]
    private static partial Regex RoleName();
}
