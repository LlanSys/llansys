using System.Net;
using LlanSys.Tests.Integration.Infrastructure;

namespace LlanSys.Tests.Integration.Public;

[Collection(WebTestGroup.Name)]
public sealed class PublicSiteTests(LlanSysWebFactory factory)
{
    [Theory]
    [InlineData("/")]
    [InlineData("/products")]
    [InlineData("/products/llaned")]
    [InlineData("/products/llanpharm")]
    [InlineData("/trial/llanpos")]
    [InlineData("/about")]
    public async Task PublicPagesRenderOnTheServer(string path)
    {
        var response = await factory.CreateBrowserClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("LlanSys", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CatalogueListsAllSevenSeededProducts()
    {
        var html = await factory.CreateBrowserClient().GetStringAsync("/products");

        foreach (var name in new[] { "LlanEd", "LlanPay", "LlanPOS", "LlanSacco", "LlanAssure", "LlanHealth", "LlanPharm" })
        {
            Assert.Contains($"class=\"product-name\">{name}<", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task UnknownProductIsNotFound()
    {
        var response = await factory.CreateBrowserClient().GetAsync("/products/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ResponsesCarrySecurityHeadersAndAReference()
    {
        var response = await factory.CreateBrowserClient().GetAsync("/");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        var csp = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("frame-ancestors 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("script-src 'self'", csp, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(response.Headers.GetValues("X-Request-ID").Single()));
    }

    [Fact]
    public async Task SignInPageIsNeverCached()
    {
        var response = await factory.CreateBrowserClient().GetAsync("/account/login");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task HealthChecksReportReady()
    {
        var response = await factory.CreateBrowserClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
