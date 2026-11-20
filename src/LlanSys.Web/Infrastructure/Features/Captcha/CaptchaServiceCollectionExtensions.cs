using LlanSys.Web.SharedKernel.Security;
using Microsoft.Extensions.Options;

namespace LlanSys.Web.Infrastructure.Features.Captcha;

public static class CaptchaServiceCollectionExtensions
{
    private const string TurnstileOrigin = "https://challenges.cloudflare.com";

    public static IServiceCollection AddCaptcha(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<CaptchaSettings>()
            .Bind(configuration.GetSection(CaptchaSettings.SectionName))
            .Validate(s => s.Provider is "None" or "Turnstile", "Captcha:Provider must be None or Turnstile.")
            .Validate(
                s => s.Provider != "None" || !environment.IsProduction() || s.AllowNoneInProduction,
                "Captcha:Provider is None in Production, so public forms have no CAPTCHA. Configure Turnstile.")
            .Validate(
                s => s.Provider != "Turnstile" || (!string.IsNullOrWhiteSpace(s.SiteKey) && !string.IsNullOrWhiteSpace(s.SecretKey)),
                "Captcha:SiteKey and Captcha:SecretKey are required for Turnstile.")
            .ValidateOnStart();

        var provider = configuration[$"{CaptchaSettings.SectionName}:Provider"] ?? "None";
        if (provider == "Turnstile")
        {
            services.AddHttpClient<ICaptchaVerifier, TurnstileCaptchaVerifier>(c => c.Timeout = TimeSpan.FromSeconds(10));

            // The widget's script and iframe come from Cloudflare, so the Content-Security-Policy must allow them.
            services.PostConfigure<SecurityHeadersSettings>(s =>
            {
                s.ExtraScriptSources.Add(TurnstileOrigin);
                s.ExtraFrameSources.Add(TurnstileOrigin);
                s.ExtraConnectSources.Add(TurnstileOrigin);
            });
        }
        else
        {
            services.AddSingleton<ICaptchaVerifier, NoCaptchaVerifier>();
        }

        return services;
    }
}
