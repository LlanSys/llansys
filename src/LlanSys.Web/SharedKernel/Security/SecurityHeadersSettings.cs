namespace LlanSys.Web.SharedKernel.Security;

/// <summary>Configuration section <c>SecurityHeaders</c>.</summary>
public sealed class SecurityHeadersSettings
{
    public const string SectionName = "SecurityHeaders";

    /// <summary>
    /// When true the policy is sent as <c>Content-Security-Policy-Report-Only</c>: violations are reported to
    /// <c>/csp-report</c> and logged, but nothing is blocked. Use while rolling out a policy change.
    /// </summary>
    public bool CspReportOnly
    {
        get; set;
    }

    /// <summary>Extra origins allowed to serve scripts (e.g. a CAPTCHA provider).</summary>
    public List<string> ExtraScriptSources { get; set; } = [];

    /// <summary>Extra origins allowed in frames (e.g. a CAPTCHA widget).</summary>
    public List<string> ExtraFrameSources { get; set; } = [];

    /// <summary>Extra origins the page may connect to with fetch/XHR.</summary>
    public List<string> ExtraConnectSources { get; set; } = [];
}
