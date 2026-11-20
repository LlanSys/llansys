using System.Security.Claims;
using LlanSys.Web.Application.Features.Staff.Common;
using LlanSys.Web.Domain.Features.Staff;

namespace LlanSys.Tests.Unit.Domain;

public sealed class StaffPermissionTests
{
    [Fact]
    public void AdminHoldsEveryPermission()
    {
        Assert.Equal(
            StaffPermissions.All.Select(p => p.Key).Order(),
            BuiltInRoles.DefaultPermissions[BuiltInRoles.Admin].Order());
    }

    [Fact]
    public void BuiltInRolesOnlyUseKnownPermissions()
    {
        Assert.All(BuiltInRoles.DefaultPermissions.Values.SelectMany(p => p), p => Assert.True(StaffPermissions.IsKnown(p)));
    }

    [Fact]
    public void ActorComesFromThePrincipalsClaims()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "user-1"),
                new Claim(ClaimTypes.Name, "sales@llansys.test"),
                new Claim(StaffPermissions.ClaimType, StaffPermissions.LeadsManage),
                new Claim(StaffPermissions.ClaimType, StaffPermissions.StaffManage)
            ],
            "test"));

        var actor = StaffActor.From(principal);

        Assert.Equal("user-1", actor.UserId);
        Assert.Equal("sales@llansys.test", actor.Email);
        Assert.True(actor.Has(StaffPermissions.StaffManage));
        Assert.False(actor.Has(StaffPermissions.RolesManage));
    }

    [Fact]
    public void NobodyCanDelegateAccessTheyDoNotHold()
    {
        var actor = new StaffActor("1", "a@llansys.test", new HashSet<string> { StaffPermissions.LeadsManage, StaffPermissions.StaffManage });

        Assert.True(actor.CanDelegate([StaffPermissions.LeadsManage]));
        Assert.True(actor.CanDelegate([]));
        Assert.False(actor.CanDelegate([StaffPermissions.LeadsManage, StaffPermissions.ProductsEdit]));
        Assert.False(actor.CanDelegate(BuiltInRoles.DefaultPermissions[BuiltInRoles.Admin]));
    }
}
