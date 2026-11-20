namespace LlanSys.Web.SharedKernel.Security;

/// <summary>Configuration section <c>RateLimiting</c>: fixed windows, counted per client IP.</summary>
public sealed class RateLimitingSettings
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    /// <summary>Form posts to public pages (contact, support, trials…).</summary>
    public WindowSettings PublicForms { get; set; } = new() { PermitLimit = 10, WindowSeconds = 600 };

    /// <summary>Sign-in, two-factor and other /account posts.</summary>
    public WindowSettings Account { get; set; } = new() { PermitLimit = 10, WindowSeconds = 300 };

    /// <summary>Browser Content-Security-Policy reports.</summary>
    public WindowSettings CspReports { get; set; } = new() { PermitLimit = 30, WindowSeconds = 60 };

    public sealed class WindowSettings
    {
        public int PermitLimit
        {
            get; set;
        }

        public int WindowSeconds
        {
            get; set;
        }
    }
}
