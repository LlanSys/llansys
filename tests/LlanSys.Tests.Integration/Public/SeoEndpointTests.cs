using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LlanSys.Tests.Integration.Infrastructure;
using LlanSys.Web.Application.Features.Products.Admin.SaveProduct;
using LlanSys.Web.Application.Features.Proof.Admin.EditProof;
using LlanSys.Web.Domain.Features.Products;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace LlanSys.Tests.Integration.Public;

[Collection(WebTestGroup.Name)]
public sealed partial class SeoEndpointTests(LlanSysWebFactory factory)
{
    private static readonly XNamespace Sm = "http://www.sitemaps.org/schemas/sitemap/0.9";

    [Fact]
    public async Task RobotsBlocksStaffAndFormPagesAndPointsToTheSitemap()
    {
        var robots = await Client().GetStringAsync("/robots.txt");

        Assert.Contains("Disallow: /admin", robots, StringComparison.Ordinal);
        Assert.Contains("Disallow: /account", robots, StringComparison.Ordinal);
        Assert.Matches(@"Sitemap: https?://\S+/sitemap\.xml", robots);
    }

    [Fact]
    public async Task SitemapListsOnlyPublishedPages()
    {
        // A draft product must never appear.
        var save = ActivatorUtilities.CreateInstance<SaveProduct>(factory.Services);
        var draftSlug = $"draft-{Guid.NewGuid().ToString("N")[..8]}";
        var created = await save.HandleAsync(
            new ProductEditorModel
            {
                Slug = draftSlug,
                Name = "Draft",
                Tagline = "t",
                Summary = "s",
                ProblemStatement = "p",
                Audience = "a",
                AccentColor = "#000000"
            },
            CancellationToken.None);
        Assert.True(created.IsSuccess, created.Message);

        var doc = XDocument.Parse(await Client().GetStringAsync("/sitemap.xml"));
        var locs = doc.Descendants(Sm + "loc").Select(l => new Uri(l.Value).AbsolutePath).ToList();

        Assert.Contains("/products/llaned", locs);
        Assert.Contains("/products", locs);
        Assert.DoesNotContain($"/products/{draftSlug}", locs);
        Assert.DoesNotContain("/accessibility", locs);
        Assert.DoesNotContain(locs, l => l.StartsWith("/admin", StringComparison.Ordinal) || l.StartsWith("/account", StringComparison.Ordinal));
        Assert.All(
            doc.Descendants(Sm + "url").Where(u => u.Element(Sm + "loc")!.Value.Contains("/products/", StringComparison.Ordinal)),
            u => Assert.NotNull(u.Element(Sm + "lastmod")));
    }

    [Theory]
    [InlineData("/og/site.png")]
    [InlineData("/og/logo.png")]
    [InlineData("/og/product/llaned.png")]
    public async Task ShareImagesRender(string path)
    {
        var response = await Client().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        using var bitmap = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
        Assert.NotNull(bitmap);
    }

    [Fact]
    public async Task ShareImagesExistOnlyForPublishedPages()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync("/og/product/not-a-product.png")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync("/og/case-study/not-a-case-study.png")).StatusCode);
    }

    [Fact]
    public async Task ProductPagesDescribeTheSoftwareFaqsAndShareImage()
    {
        var html = await Client().GetStringAsync("/products/llaned");

        Assert.Contains("og:image\" content=\"", html, StringComparison.Ordinal);
        Assert.Contains("/og/product/llaned.png", html, StringComparison.Ordinal);

        var json = JsonDocument.Parse(JsonLd().Match(html).Groups[1].Value);
        var types = json.RootElement.GetProperty("@graph").EnumerateArray().Select(e => e.GetProperty("@type").GetString()).ToList();
        Assert.Contains("SoftwareApplication", types);
        Assert.Contains("FAQPage", types);
        Assert.Contains("BreadcrumbList", types);
    }

    [Fact]
    public async Task HomePageDescribesTheOrganisation()
    {
        var html = await Client().GetStringAsync("/");

        var json = JsonDocument.Parse(JsonLd().Match(html).Groups[1].Value);
        Assert.Contains(json.RootElement.GetProperty("@graph").EnumerateArray(), e => e.GetProperty("@type").GetString() == "Organization");
    }

    [Fact]
    public async Task RenamedCaseStudyAddressesRedirectPermanentlyWithoutChains()
    {
        var proof = ActivatorUtilities.CreateInstance<EditProof>(factory.Services);
        var first = $"first-{Guid.NewGuid().ToString("N")[..8]}";
        var second = $"second-{Guid.NewGuid().ToString("N")[..8]}";
        var saved = await proof.SaveCaseStudyAsync(
            new CaseStudyModel
            {
                Slug = first,
                Title = "Moving",
                Organisation = "Test Org",
                Summary = "s",
                ConsentReceived = true,
                IsPublished = true
            },
            "editor@llansys.test",
            CancellationToken.None);
        Assert.True(saved.IsSuccess, saved.Message);

        await RenameAsync(proof, saved.Data, second);
        var moved = await Client().GetAsync($"/case-studies/{first}");
        Assert.Equal(HttpStatusCode.MovedPermanently, moved.StatusCode);
        Assert.Equal($"/case-studies/{second}", moved.Headers.Location!.OriginalString);

        // Renaming back makes the first address live again (no redirect loop) and points the second to it.
        await RenameAsync(proof, saved.Data, first);
        Assert.Equal(HttpStatusCode.OK, (await Client().GetAsync($"/case-studies/{first}")).StatusCode);
        Assert.Equal($"/case-studies/{first}", (await Client().GetAsync($"/case-studies/{second}")).Headers.Location!.OriginalString);
    }

    private static async Task RenameAsync(EditProof proof, Guid id, string slug)
    {
        var model = (await proof.LoadCaseStudyAsync(id, CancellationToken.None))!;
        model.Slug = slug;
        var result = await proof.SaveCaseStudyAsync(model, "editor@llansys.test", CancellationToken.None);
        Assert.True(result.IsSuccess, result.Message);
    }

    private HttpClient Client()
    {
        return factory.CreateBrowserClient();
    }

    // Blazor encodes "+" in attributes as &#x2B;, which HTML parsers (and search engines) decode back to "+".
    [GeneratedRegex("<script type=\"application/ld(?:\\+|&#x2B;)json\">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex JsonLd();
}
