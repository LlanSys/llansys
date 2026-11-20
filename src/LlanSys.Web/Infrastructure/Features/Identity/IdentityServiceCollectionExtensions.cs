using LlanSys.Web.Domain.Features.Staff;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LlanSys.Web.Infrastructure.Features.Identity;

public static class IdentityServiceCollectionExtensions
{
    public static IServiceCollection AddStaffIdentity(this IServiceCollection services)
    {
        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDBContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        services
            .AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/account/login";
            options.AccessDeniedPath = "/account/login";
            options.Cookie.Name = "llansys.staff";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
        });

        // One policy per permission: the user needs that permission claim, which comes from their roles.
        var authorization = services.AddAuthorizationBuilder()
            .AddPolicy(StaffPolicies.Staff, p => p.RequireAuthenticatedUser().RequireClaim(StaffPermissions.ClaimType));
        foreach (var permission in StaffPermissions.All)
        {
            authorization.AddPolicy(permission.Key, p => p.RequireAuthenticatedUser().RequireClaim(StaffPermissions.ClaimType, permission.Key));
        }

        // Invitation and password-reset links expire.
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromDays(3));

        // Cookie sessions are rechecked against the database often, so role or password changes apply quickly.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));
        services.AddCascadingAuthenticationState();
        services.AddScoped<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider, StaffRevalidatingAuthenticationStateProvider>();
        services.AddScoped<BootstrapAdminService>();

        return services;
    }

    public static async Task InitializeBootstrapAdminAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BootstrapAdminService>().EnsureAsync();
    }

    public static void MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // Binding a form value makes the endpoint validate the antiforgery token posted by the Blazor form.
        endpoints.MapPost(
            "/account/logout",
            async (SignInManager<ApplicationUser> signInManager, [FromForm] string? returnUrl) =>
            {
                await signInManager.SignOutAsync();
                return Results.LocalRedirect("/account/login");
            });
    }
}
