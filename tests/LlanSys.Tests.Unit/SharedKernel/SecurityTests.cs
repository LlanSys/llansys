using LlanSys.Web.SharedKernel.Security;
using LlanSys.Web.SharedKernel.Web;
using Microsoft.AspNetCore.Http;

namespace LlanSys.Tests.Unit.SharedKernel;

public sealed class SecurityTests
{
    [Theory]
    [InlineData("/admin", "/admin")]
    [InlineData("/admin/products?x=1", "/admin/products?x=1")]
    [InlineData("https://evil.example/", "/fallback")]
    [InlineData("//evil.example/", "/fallback")]
    [InlineData("/\\evil.example/", "/fallback")]
    [InlineData("admin", "/fallback")]
    [InlineData("", "/fallback")]
    [InlineData(null, "/fallback")]
    public void OnlyLocalReturnUrlsAreFollowed(string? url, string expected)
    {
        Assert.Equal(expected, LocalUrl.OrDefault(url, "/fallback"));
    }

    [Fact]
    public void PolicyAllowsTheSameHostSocketAndBlocksFraming()
    {
        var policy = SecurityHeadersMiddleware.BuildPolicy(Request("https", "www.llansys.test"), new SecurityHeadersSettings());

        Assert.Contains("connect-src 'self' wss://www.llansys.test", policy, StringComparison.Ordinal);
        Assert.Contains("script-src 'self';", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
        Assert.Contains("frame-src 'none'", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", policy, StringComparison.Ordinal);
    }

    [Fact]
    public void PolicyIncludesConfiguredThirdParties()
    {
        var settings = new SecurityHeadersSettings
        {
            ExtraScriptSources = ["https://challenges.cloudflare.com"],
            ExtraFrameSources = ["https://challenges.cloudflare.com"]
        };

        var policy = SecurityHeadersMiddleware.BuildPolicy(Request("http", "localhost:5064"), settings);

        Assert.Contains("script-src 'self' https://challenges.cloudflare.com", policy, StringComparison.Ordinal);
        Assert.Contains("frame-src https://challenges.cloudflare.com", policy, StringComparison.Ordinal);
        Assert.Contains("ws://localhost:5064", policy, StringComparison.Ordinal);
    }

    private static HttpRequest Request(string scheme, string host)
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        context.Request.Host = new HostString(host);
        return context.Request;
    }
}
