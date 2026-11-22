using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace LlanSys.Web.Application.Features.Content.Common;

/// <summary>
/// Shareable, expiring links that show an unpublished page exactly as it will look, to anyone holding the link
/// (e.g. a customer approving their case study). Tokens are signed and encrypted with the app's data-protection keys
/// and name one item, so a link cannot be altered to open something else. Preview pages are never indexed.
/// </summary>
public sealed class PreviewLinks(IDataProtectionProvider protection, TimeProvider clock, IConfiguration configuration)
{
    public const string QueryName = "preview";

    private readonly ITimeLimitedDataProtector protector = protection.CreateProtector("LlanSys.ContentPreview.v1").ToTimeLimitedDataProtector();

    public TimeSpan Lifetime => TimeSpan.FromDays(Math.Clamp(configuration.GetValue("Content:PreviewLinkDays", 7), 1, 30));

    /// <returns>A site-relative URL, e.g. <c>/blog/my-post?preview=…</c>.</returns>
    public string Create(string contentType, Guid contentId, string path)
    {
        var token = protector.Protect($"{contentType}:{contentId:N}", clock.GetUtcNow().Add(Lifetime));
        return $"{path}?{QueryName}={Uri.EscapeDataString(token)}";
    }

    public bool IsValid(string? token, string contentType, Guid contentId)
    {
        if (string.IsNullOrEmpty(token))
        {
            return false;
        }

        try
        {
            var payload = protector.Unprotect(token, out var expiration);
            return expiration > clock.GetUtcNow() && payload == $"{contentType}:{contentId:N}";
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
