using Microsoft.AspNetCore.Identity;

namespace LlanSys.Web.Infrastructure.Features.Identity;

/// <summary>
/// Every signed-in staff member must have two-factor sign-in turned on before reaching /admin.
/// Runs on the initial HTTP request; interactive admin pages are then covered by <see cref="StaffRevalidatingAuthenticationStateProvider"/>.
/// </summary>
public sealed class StaffMfaEnforcementMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, UserManager<ApplicationUser> users)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && context.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase))
        {
            var user = await users.GetUserAsync(context.User);
            if (user is null || !await users.GetTwoFactorEnabledAsync(user))
            {
                context.Response.Redirect("/account/manage/2fa?required=true");
                return;
            }
        }

        await next(context);
    }
}
