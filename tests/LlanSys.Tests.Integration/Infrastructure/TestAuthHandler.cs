using System.Text.Encodings.Web;
using LlanSys.Web.Infrastructure.Features.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LlanSys.Tests.Integration.Infrastructure;

/// <summary>
/// Signs a request in as a real user from the database (by email in <see cref="UserHeader"/>), with the same
/// claims the cookie sign-in would produce, including their roles. Requests without the header are anonymous.
/// </summary>
public sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string UserHeader = "X-Test-User";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var email))
        {
            return AuthenticateResult.NoResult();
        }

        var user = await users.FindByEmailAsync(email.ToString());
        if (user is null)
        {
            return AuthenticateResult.Fail("Unknown test user.");
        }

        var principal = await signIn.CreateUserPrincipalAsync(user);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }
}
