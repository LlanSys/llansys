using System.Text;

namespace LlanSys.Web.SharedKernel.Security;

public static class SecurityServiceCollectionExtensions
{
    public static IServiceCollection AddSecurityHeaders(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<SecurityHeadersSettings>()
            .Bind(configuration.GetSection(SecurityHeadersSettings.SectionName))
            .ValidateOnStart();

        return services;
    }

    /// <summary>
    /// Receives browser CSP violation reports. Reports are size-capped, rate limited by the browser itself,
    /// and logged as warnings so a policy that blocks something legitimate is noticed quickly.
    /// </summary>
    public static void MapCspReportEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
            "/csp-report",
            async (HttpContext context, ILogger<SecurityHeadersSettings> logger) =>
            {
                const int maxBytes = 8 * 1024;
                using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
                var buffer = new char[maxBytes];
                var read = await reader.ReadBlockAsync(buffer.AsMemory(), context.RequestAborted);
                CspReportLog.Violation(logger, new string(buffer, 0, read));
                return Results.NoContent();
            })
            .DisableAntiforgery()
            .Accepts<object>("application/csp-report", "application/json", "application/reports+json");
    }
}

internal static partial class CspReportLog
{
    [LoggerMessage(
        EventId = 4001,
        Level = LogLevel.Warning,
        Message = "Content-Security-Policy violation: {Report}")]
    public static partial void Violation(ILogger logger, string report);
}
