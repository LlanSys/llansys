using System.Net;

namespace LlanSys.Web.SharedKernel.Security;

/// <summary>Checks a CAPTCHA token on the server. Implementations live in Infrastructure/Features/Captcha.</summary>
public interface ICaptchaVerifier
{
    /// <summary>False when the browser shows no widget (provider "None"), so pages can skip rendering it.</summary>
    bool IsEnabled
    {
        get;
    }

    /// <summary>Public site key the widget needs, or null when disabled.</summary>
    string? SiteKey
    {
        get;
    }

    Task<bool> VerifyAsync(string? token, IPAddress? remoteIp, CancellationToken cancellationToken);
}
