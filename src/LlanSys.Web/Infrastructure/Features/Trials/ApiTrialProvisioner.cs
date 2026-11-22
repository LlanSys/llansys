using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LlanSys.Web.Application.Features.Trials.Common;
using LlanSys.Web.Domain.Features.Trials;
using Microsoft.Extensions.Options;

namespace LlanSys.Web.Infrastructure.Features.Trials;

/// <summary>
/// Creates a trial account by calling the product's provisioning endpoint. Requests are signed
/// (<c>X-LlanSys-Signature: sha256=HMAC(secret, timestamp + "." + body)</c>) and carry the request id as an
/// idempotency key, so a retry after a timeout never creates a second account.
/// </summary>
public sealed class ApiTrialProvisioner(HttpClient http, IOptions<TrialSettings> options, TimeProvider clock, ILogger<ApiTrialProvisioner> logger) : ITrialProvisioner
{
    public const string SignatureHeader = "X-LlanSys-Signature";
    public const string TimestampHeader = "X-LlanSys-Timestamp";
    public const string IdempotencyHeader = "Idempotency-Key";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ProvisionTrialResult> ProvisionAsync(string productSlug, ProvisionTrialCommand command, CancellationToken cancellationToken)
    {
        var settings = options.Value.For(productSlug);
        if (!settings.IsApi || settings.Endpoint is null || settings.Secret is null)
        {
            return ProvisionTrialResult.Fail("This product is not set up for automatic provisioning.");
        }

        var body = JsonSerializer.Serialize(command, Json);
        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Post, settings.Endpoint)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add(TimestampHeader, timestamp);
        request.Headers.Add(SignatureHeader, "sha256=" + Sign(settings.Secret, timestamp, body));
        request.Headers.Add(IdempotencyHeader, command.RequestId.ToString());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 5, 120)));
        try
        {
            using var response = await http.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var detail = await ReadErrorAsync(response, timeout.Token);
                TrialProvisionerLog.Rejected(logger, productSlug, (int)response.StatusCode);
                return ProvisionTrialResult.Fail($"The {productSlug} provisioning service answered {(int)response.StatusCode}{detail}.");
            }

            var payload = await response.Content.ReadFromJsonAsync<ProvisionResponse>(Json, timeout.Token);
            if (payload is null || !TrialRequest.IsSafeUrl(payload.AccessUrl))
            {
                return ProvisionTrialResult.Fail("The provisioning service did not return a valid https sign-in link (accessUrl).");
            }

            return new ProvisionTrialResult(true, payload.AccessUrl, payload.Reference, payload.TrialEndsAt, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
        {
            TrialProvisionerLog.Unreachable(logger, productSlug, ex);
            return ProvisionTrialResult.Fail($"The {productSlug} provisioning service could not be reached ({ex.GetType().Name}). Try again, or provision manually.");
        }
    }

    public static string Sign(string secret, string timestamp, string body)
    {
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<ProvisionError>(Json, cancellationToken);
            return string.IsNullOrWhiteSpace(error?.Error) ? string.Empty : $": {error.Error[..Math.Min(200, error.Error.Length)]}";
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return string.Empty;
        }
    }

    private sealed record ProvisionResponse(string? AccessUrl, string? Reference, DateTimeOffset? TrialEndsAt);

    private sealed record ProvisionError(string? Error);
}

internal static partial class TrialProvisionerLog
{
    [LoggerMessage(EventId = 9001, Level = LogLevel.Warning, Message = "Trial provisioning for {Product} was rejected with HTTP {Status}")]
    public static partial void Rejected(ILogger logger, string product, int status);

    [LoggerMessage(EventId = 9002, Level = LogLevel.Warning, Message = "Trial provisioning service for {Product} could not be reached")]
    public static partial void Unreachable(ILogger logger, string product, Exception exception);
}
