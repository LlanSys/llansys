using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Staff.Admin.GetStaff;

public sealed record StaffRow(
    string Id,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool InvitationPending,
    bool TwoFactorEnabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeactivatedAt,
    string? DeactivationReason);

public sealed record StaffChangeRow(string Actor, string Target, string Action, string? Detail, DateTimeOffset At);

public sealed class GetStaff(IDbContextFactory<ApplicationDBContext> contextFactory)
{
    public async Task<IReadOnlyList<StaffRow>> ListAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var roleNames = await db.Roles.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Name!, cancellationToken);
        var userRoles = await db.UserRoles.AsNoTracking().ToListAsync(cancellationToken);

        var users = await db.Users.AsNoTracking().OrderBy(u => !u.IsActive).ThenBy(u => u.DisplayName).ToListAsync(cancellationToken);
        return [.. users.Select(u => new StaffRow(
            u.Id,
            u.Email!,
            u.DisplayName,
            [.. userRoles.Where(ur => ur.UserId == u.Id).Select(ur => roleNames[ur.RoleId]).Order()],
            u.IsActive,
            u.InvitationPending,
            u.TwoFactorEnabled,
            u.CreatedAt,
            u.DeactivatedAt,
            u.DeactivationReason))];
    }

    public async Task<StaffRow?> FindAsync(string id, CancellationToken cancellationToken)
    {
        return (await ListAsync(cancellationToken)).SingleOrDefault(u => u.Id == id);
    }

    public async Task<IReadOnlyList<StaffChangeRow>> HistoryAsync(string? target, int take, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var query = db.StaffChanges.AsNoTracking();
        if (target is not null)
        {
            query = query.Where(c => c.Target == target);
        }

        return await query.OrderByDescending(c => c.At).Take(take)
            .Select(c => new StaffChangeRow(c.Actor, c.Target, c.Action, c.Detail, c.At))
            .ToListAsync(cancellationToken);
    }
}
