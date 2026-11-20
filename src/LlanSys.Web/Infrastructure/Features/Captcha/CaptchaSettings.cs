namespace LlanSys.Web.Infrastructure.Features.Captcha;

/// <summary>Configuration section <c>Captcha</c>.</summary>
public sealed class CaptchaSettings
{
    public const string SectionName = "Captcha";

    /// <summary>None | Turnstile.</summary>
    public string Provider { get; set; } = "None";

    public string SiteKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public string VerifyEndpoint { get; set; } = "https://challenges.cloudflare.com/turnstile/v0/siteverify";

    /// <summary>"None" disables the check entirely; refused in Production unless this is set.</summary>
    public bool AllowNoneInProduction
    {
        get; set;
    }
}
