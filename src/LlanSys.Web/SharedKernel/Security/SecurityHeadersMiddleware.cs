using Microsoft.Extensions.Options;

namespace LlanSys.Web.SharedKernel.Security;

/// <summary>
/// Adds security headers and a Content-Security-Policy to every response.
/// The policy allows what the site actually uses: its own scripts (blazor.web.js), the Interactive Server
/// WebSocket on the same host, Google Fonts, inline style attributes (accent colours, Blazor), and any
/// configured third parties such as a CAPTCHA provider.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IOptions<SecurityHeadersSettings> options)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            ApplyHeaders(context, options.Value);
            return Task.CompletedTask;
        });

        return next(context);
    }

    private static void ApplyHeaders(HttpContext context, SecurityHeadersSettings settings)
    {
        var headers = context.Response.Headers;

        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";

        var cspHeader = settings.CspReportOnly ? "Content-Security-Policy-Report-Only" : "Content-Security-Policy";
        headers[cspHeader] = BuildPolicy(context.Request, settings);

        // Staff pages and sign-in must never be stored by browsers or shared caches.
        var path = context.Request.Path;
        if (path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/account", StringComparison.OrdinalIgnoreCase))
        {
            headers.CacheControl = "no-store";
            headers.Pragma = "no-cache";

            // Invitation and reset links carry tokens in the URL: never send it anywhere as a referrer.
            if (path.StartsWithSegments("/account", StringComparison.OrdinalIgnoreCase))
            {
                headers["Referrer-Policy"] = "no-referrer";
            }
        }
    }

    public static string BuildPolicy(HttpRequest request, SecurityHeadersSettings settings)
    {
        // Interactive Server uses a WebSocket to this same host. Older browsers do not treat 'self' as
        // covering ws(s)://, so the exact socket origin is listed too.
        var socketScheme = request.IsHttps ? "wss" : "ws";
        var socketOrigin = $"{socketScheme}://{request.Host.Value}";

        static string Join(params IEnumerable<string>[] parts)
        {
            return string.Join(' ', parts.SelectMany(p => p).Distinct());
        }

        var directives = new[]
        {
            "default-src 'self'",
            "base-uri 'self'",
            "object-src 'none'",
            "frame-ancestors 'none'",
            "form-action 'self'",
            "img-src 'self' data:",
            "font-src 'self' https://fonts.gstatic.com",
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
            "script-src " + Join(["'self'"], settings.ExtraScriptSources),
            "connect-src " + Join(["'self'", socketOrigin], settings.ExtraConnectSources),
            "frame-src " + (settings.ExtraFrameSources.Count == 0 ? "'none'" : Join(settings.ExtraFrameSources)),
            "worker-src 'none'",
            "manifest-src 'self'",
            "report-uri /csp-report"
        };

        return string.Join("; ", directives);
    }
}
