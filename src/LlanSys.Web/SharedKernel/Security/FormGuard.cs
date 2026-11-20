using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace LlanSys.Web.SharedKernel.Security;

/// <summary>
/// Cheap bot checks for public forms, used together with the CAPTCHA and rate limits:
/// a signed "form shown at" stamp (rejects instant submissions and replays of very old pages) and a salted
/// hash of the sender's IP so abuse can be traced without storing the address itself.
/// </summary>
public sealed class FormGuard(IDataProtectionProvider dataProtection, TimeProvider clock, IConfiguration configuration)
{
    public static readonly TimeSpan MinimumFillTime = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan MaximumFormAge = TimeSpan.FromHours(4);

    private readonly IDataProtector protector = dataProtection.CreateProtector("LlanSys.FormGuard.v1");

    public string IssueToken()
    {
        return protector.Protect(clock.GetUtcNow().UtcTicks.ToString(CultureInfo.InvariantCulture));
    }

    public FormGuardResult Check(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return FormGuardResult.Invalid;
        }

        long ticks;
        try
        {
            ticks = long.Parse(protector.Unprotect(token), CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return FormGuardResult.Invalid;
        }

        var age = clock.GetUtcNow() - new DateTimeOffset(ticks, TimeSpan.Zero);
        if (age < MinimumFillTime)
        {
            return FormGuardResult.TooFast;
        }

        return age > MaximumFormAge ? FormGuardResult.Expired : FormGuardResult.Ok;
    }

    public string? HashIp(System.Net.IPAddress? address)
    {
        if (address is null)
        {
            return null;
        }

        var pepper = configuration["Platform:IpHashPepper"] ?? string.Empty;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(pepper + "|" + address));
        return Convert.ToHexStringLower(hash);
    }
}

public enum FormGuardResult
{
    Ok = 0,
    Invalid = 1,
    TooFast = 2,
    Expired = 3
}
