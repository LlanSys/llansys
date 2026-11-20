using System.Net;
using LlanSys.Tests.Integration.Infrastructure;
using LlanSys.Web.Infrastructure.Features.Identity;

namespace LlanSys.Tests.Integration.Admin;

[Collection(WebTestGroup.Name)]
public sealed class AdminAccessTests(LlanSysWebFactory factory)
{
    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/products")]
    [InlineData("/admin/trials")]
    [InlineData("/admin/leads")]
    [InlineData("/admin/email")]
    public async Task AnonymousVisitorsAreSentToSignIn(string path)
    {
        var response = await factory.CreateBrowserClient().GetAsync(path);

        AssertRedirectTo(response, "/account/login");
    }

    [Fact]
    public async Task StaffWithoutTwoFactorMustSetItUpFirst()
    {
        await factory.EnsureStaffAsync("no-mfa@llansys.test", StaffRoles.Admin, twoFactorEnabled: false);

        var response = await factory.CreateClientAs("no-mfa@llansys.test").GetAsync("/admin");

        AssertRedirectTo(response, "/account/manage/2fa");
    }

    [Theory]
    [InlineData(StaffRoles.Admin, "/admin", true)]
    [InlineData(StaffRoles.Admin, "/admin/products", true)]
    [InlineData(StaffRoles.Admin, "/admin/trials", true)]
    [InlineData(StaffRoles.Editor, "/admin/products", true)]
    [InlineData(StaffRoles.Editor, "/admin/trials", false)]
    [InlineData(StaffRoles.Sales, "/admin/trials", true)]
    [InlineData(StaffRoles.Sales, "/admin/products", false)]
    [InlineData(StaffRoles.Sales, "/admin/leads", true)]
    [InlineData(StaffRoles.Sales, "/admin/email", true)]
    [InlineData(StaffRoles.Editor, "/admin/leads", false)]
    [InlineData(StaffRoles.Editor, "/admin/email", false)]
    public async Task EachRoleReachesOnlyItsOwnAdminPages(string role, string path, bool allowed)
    {
        var email = $"{role.ToLowerInvariant()}@llansys.test";
        await factory.EnsureStaffAsync(email, role, twoFactorEnabled: true);

        var response = await factory.CreateClientAs(email).GetAsync(path);

        if (allowed)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        else
        {
            // Forbidden staff are sent to the sign-in page (the cookie's access-denied path), never shown the page.
            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
            AssertRedirectTo(response, "/account/login");
        }
    }

    private static void AssertRedirectTo(HttpResponseMessage response, string path)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(path, response.Headers.Location!.IsAbsoluteUri ? response.Headers.Location.AbsolutePath : response.Headers.Location.OriginalString, StringComparison.OrdinalIgnoreCase);
    }
}
