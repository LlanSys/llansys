using LlanSys.Web.Infrastructure.Features.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace LlanSys.Web.Application.Features.Staff.Common;

/// <summary>
/// Single-use account links. Tokens are bound to a purpose that includes the email address and to the user's
/// security stamp, so re-inviting, deactivating or changing the password invalidates every earlier link.
/// </summary>
public static class StaffTokens
{
    public static string InvitationPurpose(ApplicationUser user)
    {
        return $"StaffInvitation:{user.Email}";
    }

    public static async Task<string> InvitationLinkAsync(UserManager<ApplicationUser> users, ApplicationUser user, string origin)
    {
        var token = await users.GenerateUserTokenAsync(user, TokenOptions.DefaultProvider, InvitationPurpose(user));
        return Link(origin, "account/accept-invitation", user.Id, token);
    }

    public static async Task<string> PasswordResetLinkAsync(UserManager<ApplicationUser> users, ApplicationUser user, string origin)
    {
        var token = await users.GeneratePasswordResetTokenAsync(user);
        return Link(origin, "account/reset-password", user.Id, token);
    }

    private static string Link(string origin, string path, string userId, string token)
    {
        // Base64Url so the token survives email clients and URL handling unchanged.
        var encoded = WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(token));
        return $"{origin.TrimEnd('/')}/{path}?user={Uri.EscapeDataString(userId)}&token={encoded}";
    }

    public static string? Decode(string? encoded)
    {
        if (string.IsNullOrEmpty(encoded))
        {
            return null;
        }

        try
        {
            return System.Text.Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encoded));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
