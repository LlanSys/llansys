using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using LlanSys.Web.SharedKernel.Security;
using Microsoft.Extensions.Options;

namespace LlanSys.Web.Infrastructure.Features.Captcha;

/// <summary>No CAPTCHA (local development and tests). Refused in Production by settings validation.</summary>
public sealed class NoCaptchaVerifier : ICaptchaVerifier
{
    public bool IsEnabled => false;

    public string? SiteKey => null;

    public Task<bool> VerifyAsync(string? token, IPAddress? remoteIp, CancellationToken cancellationToken)
    {
        return Task.FromResult(true);
    }
}

/// <summary>Cloudflare Turnstile: the token from the widget is checked with Cloudflare before anything is saved.</summary>
public sealed class TurnstileCaptchaVerifier(
    HttpClient http,
    IOptions<CaptchaSettings> options,
    ILogger<TurnstileCaptchaVerifier> logger) : ICaptchaVerifier
{
    public bool IsEnabled => true;

    public string? SiteKey => options.Value.SiteKey;

    public async Task<bool> VerifyAsync(string? token, IPAddress? remoteIp, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2048)
        {
            return false;
        }

        var values = new Dictionary<string, string>
        {
            ["secret"] = options.Value.SecretKey,
            ["response"] = token
        };
        if (remoteIp is not null)
        {
            values["remoteip"] = remoteIp.ToString();
        }

        try
        {
            using var content = new FormUrlEncodedContent(values);
            using var response = await http.PostAsync(options.Value.VerifyEndpoint, content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                CaptchaLog.Rejected(logger, $"http-{(int)response.StatusCode}");
                return false;
            }

            var result = await response.Content.ReadFromJsonAsync<TurnstileResponse>(cancellationToken);
            if (result is not { Success: true })
            {
                CaptchaLog.Rejected(logger, string.Join(',', result?.ErrorCodes ?? ["no-response"]));
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // Fail closed: if Cloudflare cannot be reached the submission is refused and the visitor is asked to retry.
            CaptchaLog.Rejected(logger, ex.GetType().Name);
            return false;
        }
    }

    private sealed record TurnstileResponse(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("error-codes")] string[]? ErrorCodes);
}

internal static partial class CaptchaLog
{
    [LoggerMessage(EventId = 7001, Level = LogLevel.Warning, Message = "CAPTCHA verification rejected: {Reason}")]
    public static partial void Rejected(ILogger logger, string reason);
}
