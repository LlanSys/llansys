using System.Net;
using System.Text.RegularExpressions;
using LlanSys.Tests.Integration.Infrastructure;
using LlanSys.Web.Application.Features.Staff.Admin.ChangeStaffAccess;
using LlanSys.Web.Application.Features.Staff.Admin.InviteStaff;
using LlanSys.Web.Application.Features.Staff.Admin.ManageRoles;
using LlanSys.Web.Application.Features.Staff.Common;
using LlanSys.Web.Application.Features.Staff.Public.AccountRecovery;
using LlanSys.Web.Domain.Features.Staff;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LlanSys.Tests.Integration.Admin;

[Collection(WebTestGroup.Name)]
public sealed partial class StaffManagementTests(LlanSysWebFactory factory)
{
    private const string Password = "A-Strong-Test-Passphrase-1";

    private static readonly StaffActor Admin = new("admin-actor", "boss@llansys.test", BuiltInRoles.DefaultPermissions[BuiltInRoles.Admin].ToHashSet());

    [Fact]
    public async Task InvitedStaffSetAPasswordWithTheEmailedLinkOnce()
    {
        var email = Unique("invitee");

        var invited = await Get<InviteStaff>().HandleAsync(new InviteStaffRequest(email, "New Person", [BuiltInRoles.Sales]), Admin, CancellationToken.None);
        Assert.True(invited.IsSuccess, invited.Message);

        var user = await FindAsync(email);
        Assert.True(user!.InvitationPending);
        Assert.Equal([BuiltInRoles.Sales], await WithUsers(u => u.GetRolesAsync(user)));

        var (userId, token) = await LinkFromEmailAsync(email, "accept-invitation");
        Assert.Equal("New Person", await Get<AccountRecovery>().InvitedNameAsync(userId, token));

        var accepted = await Get<AccountRecovery>().AcceptInvitationAsync(userId, token, Password, CancellationToken.None);
        Assert.True(accepted.IsSuccess, accepted.Message);

        user = await FindAsync(email);
        Assert.False(user!.InvitationPending);
        Assert.True(user.EmailConfirmed);
        Assert.True(await WithUsers(u => u.CheckPasswordAsync(user, Password)));

        var reused = await Get<AccountRecovery>().AcceptInvitationAsync(userId, token, "Another-Passphrase-123", CancellationToken.None);
        Assert.Equal("account.invalid_link", reused.Error!.Code);
    }

    [Fact]
    public async Task StaffCanOnlyGiveRolesWithinTheirOwnAccess()
    {
        var staffManager = new StaffActor("sm", "manager@llansys.test", new HashSet<string> { StaffPermissions.StaffManage, StaffPermissions.LeadsManage });

        var asAdmin = await Get<InviteStaff>().HandleAsync(new InviteStaffRequest(Unique("escalate"), "X", [BuiltInRoles.Admin]), staffManager, CancellationToken.None);
        var asEditor = await Get<InviteStaff>().HandleAsync(new InviteStaffRequest(Unique("escalate"), "X", [BuiltInRoles.Editor]), staffManager, CancellationToken.None);

        Assert.Equal("staff.delegation", asAdmin.Error!.Code);
        Assert.Equal("staff.delegation", asEditor.Error!.Code);
    }

    [Fact]
    public async Task WithoutStaffManageNothingCanBeChanged()
    {
        var viewer = new StaffActor("v", "viewer@llansys.test", new HashSet<string> { StaffPermissions.StaffView });

        var invite = await Get<InviteStaff>().HandleAsync(new InviteStaffRequest(Unique("x"), "X", [BuiltInRoles.Sales]), viewer, CancellationToken.None);
        var target = await factory.EnsureStaffAsync(Unique("target"), BuiltInRoles.Sales, twoFactorEnabled: true);
        var deactivate = await Get<ChangeStaffAccess>().DeactivateAsync(target.Id, "test", viewer, CancellationToken.None);

        Assert.Equal("staff.forbidden", invite.Error!.Code);
        Assert.Equal("staff.forbidden", deactivate.Error!.Code);
    }

    [Fact]
    public async Task DeactivationBlocksSignInAndEndsSessionsUntilReactivated()
    {
        var target = await factory.EnsureStaffAsync(Unique("leaver"), BuiltInRoles.Sales, twoFactorEnabled: true);
        var stampBefore = target.SecurityStamp;

        var deactivated = await Get<ChangeStaffAccess>().DeactivateAsync(target.Id, "Left the company", Admin, CancellationToken.None);
        Assert.True(deactivated.IsSuccess, deactivated.Message);

        var user = await FindAsync(target.Email!);
        Assert.False(user!.IsActive);
        Assert.Equal("Left the company", user.DeactivationReason);
        Assert.NotEqual(stampBefore, user.SecurityStamp);
        Assert.True((await SignInCheckAsync(target.Email!)).IsLockedOut);

        var reactivated = await Get<ChangeStaffAccess>().ReactivateAsync(target.Id, Admin, CancellationToken.None);
        Assert.True(reactivated.IsSuccess);
        Assert.Equal((false, true), await SignInCheckAsync(target.Email!));
    }

    [Fact]
    public async Task NobodyCanDeactivateThemselves()
    {
        var me = await factory.EnsureStaffAsync(Unique("self"), BuiltInRoles.Admin, twoFactorEnabled: true);
        var actor = Admin with
        {
            UserId = me.Id,
            Email = me.Email!
        };

        var result = await Get<ChangeStaffAccess>().DeactivateAsync(me.Id, "oops", actor, CancellationToken.None);

        Assert.Equal("staff.rejected", result.Error!.Code);
    }

    [Fact]
    public async Task ResettingTwoFactorForcesANewAuthenticator()
    {
        var target = await factory.EnsureStaffAsync(Unique("lostphone"), BuiltInRoles.Sales, twoFactorEnabled: true);

        var reset = await Get<ChangeStaffAccess>().ResetTwoFactorAsync(target.Id, Admin, CancellationToken.None);

        Assert.True(reset.IsSuccess);
        Assert.False((await FindAsync(target.Email!))!.TwoFactorEnabled);
    }

    [Fact]
    public async Task ForgottenPasswordFlowOnlyEmailsRealStaffAndLinksWorkOnce()
    {
        var unknown = Unique("nobody");
        await Get<AccountRecovery>().RequestPasswordResetAsync(unknown, CancellationToken.None);
        Assert.Equal(0, await CountEmailsToAsync(unknown));

        var staff = await factory.EnsureStaffAsync(Unique("forgetful"), BuiltInRoles.Sales, twoFactorEnabled: true);
        await Get<AccountRecovery>().RequestPasswordResetAsync(staff.Email!, CancellationToken.None);
        var (userId, token) = await LinkFromEmailAsync(staff.Email!, "reset-password");

        var reset = await Get<AccountRecovery>().ResetPasswordAsync(userId, token, Password, CancellationToken.None);
        var again = await Get<AccountRecovery>().ResetPasswordAsync(userId, token, "Yet-Another-Passphrase-9", CancellationToken.None);

        Assert.True(reset.IsSuccess, reset.Message);
        Assert.Equal("account.invalid_link", again.Error!.Code);
        Assert.True(await WithUsers(async u => await u.CheckPasswordAsync((await u.FindByEmailAsync(staff.Email!))!, Password)));
    }

    [Fact]
    public async Task CustomRolesGrantExactlyTheirPermissions()
    {
        var roleName = $"Support {Guid.NewGuid().ToString("N")[..6]}";
        var saved = await Get<ManageRoles>().SaveAsync(null, roleName, [StaffPermissions.LeadsManage], Admin, CancellationToken.None);
        Assert.True(saved.IsSuccess, saved.Message);

        var email = Unique("support-agent");
        await factory.EnsureStaffAsync(email, roleName, twoFactorEnabled: true);
        var client = factory.CreateClientAs(email);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin/leads")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/admin/staff")).StatusCode);
    }

    [Fact]
    public async Task RoleChangesRespectDelegationAndTheLockedAdminRole()
    {
        var leadsOnly = new StaffActor("r", "roles@llansys.test", new HashSet<string> { StaffPermissions.RolesManage, StaffPermissions.LeadsManage });
        var adminRole = (await Get<ManageRoles>().ListAsync(CancellationToken.None)).Single(r => r.Name == BuiltInRoles.Admin);

        var escalate = await Get<ManageRoles>().SaveAsync(null, $"Sneaky {Guid.NewGuid().ToString("N")[..6]}", [StaffPermissions.StaffManage], leadsOnly, CancellationToken.None);
        var editAdmin = await Get<ManageRoles>().SaveAsync(adminRole.Id, BuiltInRoles.Admin, [StaffPermissions.LeadsManage], Admin, CancellationToken.None);

        Assert.Equal("roles.delegation", escalate.Error!.Code);
        Assert.Equal("roles.locked", editAdmin.Error!.Code);
    }

    [Theory]
    [InlineData(StaffRoles.Admin, "/admin/staff", true)]
    [InlineData(StaffRoles.Admin, "/admin/roles", true)]
    [InlineData(StaffRoles.Admin, "/admin/staff/invite", true)]
    [InlineData(StaffRoles.Admin, "/admin/staff/history", true)]
    [InlineData(StaffRoles.Sales, "/admin/staff", false)]
    [InlineData(StaffRoles.Editor, "/admin/roles", false)]
    public async Task StaffPagesNeedStaffPermissions(string role, string path, bool allowed)
    {
        var email = $"{role.ToLowerInvariant()}@llansys.test";
        await factory.EnsureStaffAsync(email, role, twoFactorEnabled: true);

        var response = await factory.CreateClientAs(email).GetAsync(path);

        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task InvalidInvitationLinkShowsAFriendlyMessage()
    {
        var html = await factory.CreateBrowserClient().GetStringAsync("/account/accept-invitation?user=nope&token=nope");

        Assert.Matches(@"This link isn('|&#x27;|&#39;)t valid", html);
    }

    // The staff operations depend only on app-wide services and open their own scope per call.
    private T Get<T>() where T : notnull
    {
        return ActivatorUtilities.CreateInstance<T>(factory.Services);
    }

    private Task<TResult> WithUsers<TResult>(Func<UserManager<ApplicationUser>, Task<TResult>> action)
    {
        return factory.WithScopeAsync(sp => action(sp.GetRequiredService<UserManager<ApplicationUser>>()));
    }

    private Task<ApplicationUser?> FindAsync(string email)
    {
        return WithUsers(u => u.FindByEmailAsync(email));
    }

    /// <summary>What sign-in would decide, without an HTTP request: locked out, or does the password work.</summary>
    private Task<(bool IsLockedOut, bool PasswordWorks)> SignInCheckAsync(string email)
    {
        return WithUsers(async users =>
        {
            var user = (await users.FindByEmailAsync(email))!;
            var works = await users.CheckPasswordAsync(user, Password) || await users.CheckPasswordAsync(user, "Integration-Test-Password-1");
            return (await users.IsLockedOutAsync(user), works);
        });
    }

    private Task<int> CountEmailsToAsync(string email)
    {
        return factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            return await db.OutboxEmails.CountAsync(e => e.ToAddress == email);
        });
    }

    private Task<(string UserId, string Token)> LinkFromEmailAsync(string email, string path)
    {
        return factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            var body = await db.OutboxEmails.Where(e => e.ToAddress == email).OrderByDescending(e => e.CreatedAt).Select(e => e.TextBody).FirstAsync();
            var match = LinkPattern().Match(body);
            Assert.True(match.Success, "No link in email");
            Assert.Equal(path, match.Groups["path"].Value);
            return (Uri.UnescapeDataString(match.Groups["user"].Value), match.Groups["token"].Value);
        });
    }

    private static string Unique(string prefix)
    {
        return $"{prefix}-{Guid.NewGuid():N}@llansys.test";
    }

    [GeneratedRegex(@"/account/(?<path>[a-z\-]+)\?user=(?<user>[^&\s]+)&token=(?<token>[A-Za-z0-9_\-]+)")]
    private static partial Regex LinkPattern();
}
