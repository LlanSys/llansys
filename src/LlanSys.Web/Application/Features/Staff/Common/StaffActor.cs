using System.Security.Claims;
using LlanSys.Web.Domain.Features.Staff;

namespace LlanSys.Web.Application.Features.Staff.Common;

/// <summary>The signed-in staff member performing an operation, taken from the server-side principal.</summary>
public sealed record StaffActor(string UserId, string Email, IReadOnlySet<string> Permissions)
{
    public static StaffActor From(ClaimsPrincipal principal)
    {
        return new StaffActor(
            principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
            principal.Identity?.Name ?? "unknown",
            principal.FindAll(StaffPermissions.ClaimType).Select(c => c.Value).ToHashSet());
    }

    public bool Has(string permission)
    {
        return Permissions.Contains(permission);
    }

    /// <summary>Delegation rule: nobody can hand out (or take away) access they do not have themselves.</summary>
    public bool CanDelegate(IEnumerable<string> permissions)
    {
        return permissions.All(Permissions.Contains);
    }
}
