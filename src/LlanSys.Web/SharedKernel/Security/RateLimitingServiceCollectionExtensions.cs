using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace LlanSys.Web.SharedKernel.Security;

public static class RateLimitingServiceCollectionExtensions
{
    /// <summary>
    /// Limits POSTs per client IP. Static SSR forms post back to their page's URL, so the limiter works on request
    /// paths rather than per-endpoint policies. Page views (GET) and the Interactive Server connection are not limited.
    /// </summary>
    public static IServiceCollection AddRequestRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(RateLimitingSettings.SectionName).Get<RateLimitingSettings>() ?? new RateLimitingSettings();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.ContentType = "text/html; charset=utf-8";
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                await context.HttpContext.Response.WriteAsync(
                    "<!doctype html><title>Too many requests</title><body style=\"font-family:sans-serif;padding:40px\">"
                    + "<h1>Too many attempts</h1><p>Please wait a few minutes and try again.</p><p><a href=\"/\">Back to LlanSys</a></p></body>",
                    cancellationToken);
            };

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var category = Categorise(context.Request);
                if (!settings.Enabled || category is null)
                {
                    return RateLimitPartition.GetNoLimiter("unlimited");
                }

                var window = category switch
                {
                    "account" => settings.Account,
                    "csp" => settings.CspReports,
                    _ => settings.PublicForms
                };

                var client = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var limits = new FixedWindowRateLimiterOptions
                {
                    PermitLimit = window.PermitLimit,
                    Window = TimeSpan.FromSeconds(window.WindowSeconds),
                    QueueLimit = 0
                };
                return RateLimitPartition.GetFixedWindowLimiter($"{category}:{client}", _ => limits);
            });
        });

        return services;
    }

    private static string? Categorise(HttpRequest request)
    {
        if (!HttpMethods.IsPost(request.Method) || request.Path.StartsWithSegments("/_blazor"))
        {
            return null;
        }

        if (request.Path.StartsWithSegments("/csp-report"))
        {
            return "csp";
        }

        if (request.Path.StartsWithSegments("/account"))
        {
            return "account";
        }

        // Staff are already signed in and protected by 2FA; only public form posts are limited.
        return request.Path.StartsWithSegments("/admin") ? null : "forms";
    }
}
