using System.Net;
using System.Xml.Linq;
using LlanSys.Tests.Integration.Infrastructure;
using LlanSys.Web.Application.Features.Blog.Admin.EditBlog;
using LlanSys.Web.Application.Features.Content.Common;
using LlanSys.Web.Application.Features.Industries.Admin.EditIndustries;
using LlanSys.Web.Application.Features.Products.Admin.SaveProduct;
using LlanSys.Web.Application.Features.Proof.Admin.EditProof;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LlanSys.Tests.Integration.Application;

/// <summary>Phase 7: blog, industries, preview links and edit history.</summary>
[Collection(WebTestGroup.Name)]
public sealed class BlogIndustryTests(LlanSysWebFactory factory)
{
    private const string Editor = "editor@llansys.test";

    [Fact]
    public async Task DraftPostIsHiddenUntilPublishedThenListedInBlogFeedAndSitemap()
    {
        var slug = Slug("post");
        var saved = await Blog().SaveAsync(NewPost(slug, published: false), Editor, null, CancellationToken.None);
        Assert.True(saved.IsSuccess, saved.Message);

        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync($"/blog/{slug}")).StatusCode);
        Assert.DoesNotContain(slug, await Anonymous().GetStringAsync("/blog"), StringComparison.Ordinal);

        var model = (await Blog().LoadAsync(saved.Data, CancellationToken.None))!;
        model.IsPublished = true;
        Assert.True((await Blog().SaveAsync(model, Editor, null, CancellationToken.None)).IsSuccess);

        var page = await Anonymous().GetStringAsync($"/blog/{slug}");
        Assert.Contains("Collecting fees by M-Pesa", page, StringComparison.Ordinal);
        Assert.Contains("\"BlogPosting\"", page, StringComparison.Ordinal);
        Assert.Contains(slug, await Anonymous().GetStringAsync("/blog?tag=schools"), StringComparison.Ordinal);
        Assert.DoesNotContain(slug, await Anonymous().GetStringAsync("/blog?tag=unused-tag"), StringComparison.Ordinal);

        var feed = XDocument.Parse(await Anonymous().GetStringAsync("/blog/feed.xml"));
        Assert.Contains(feed.Descendants("link"), l => l.Value.EndsWith($"/blog/{slug}", StringComparison.Ordinal));
        Assert.Contains($"/blog/{slug}</loc>", await Anonymous().GetStringAsync("/sitemap.xml"), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await Anonymous().GetAsync($"/og/blog/{slug}.png")).StatusCode);
    }

    [Fact]
    public async Task PreviewLinkShowsOnlyThatDraftAndIsNotIndexed()
    {
        var slug = Slug("preview");
        var id = (await Blog().SaveAsync(NewPost(slug, published: false), Editor, null, CancellationToken.None)).Data;
        var other = (await Blog().SaveAsync(NewPost(Slug("other"), published: false), Editor, null, CancellationToken.None)).Data;
        var links = factory.Services.GetRequiredService<PreviewLinks>();

        var response = await Anonymous().GetAsync(links.Create(ContentTypes.BlogPost, id, $"/blog/{slug}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("preview-banner", html, StringComparison.Ordinal);
        Assert.Contains("noindex", html, StringComparison.Ordinal);

        // A link for another post, another content type or a tampered token does not open this draft.
        var wrongPost = links.Create(ContentTypes.BlogPost, other, $"/blog/{slug}");
        var wrongType = links.Create(ContentTypes.Industry, id, $"/blog/{slug}");
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync(wrongPost)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync(wrongType)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync($"/blog/{slug}?preview=abc")).StatusCode);
    }

    [Fact]
    public async Task EveryEditIsKeptAndAnEarlierVersionCanBeRestored()
    {
        var slug = Slug("history");
        var model = NewPost(slug, published: true);
        var id = (await Blog().SaveAsync(model, Editor, null, CancellationToken.None)).Data;

        model = (await Blog().LoadAsync(id, CancellationToken.None))!;
        model.Title = "A better title";
        Assert.True((await Blog().SaveAsync(model, Editor, "Retitled", CancellationToken.None)).IsSuccess);

        var history = factory.Services.GetRequiredService<ContentHistory>();
        var revisions = await history.ListAsync(ContentTypes.BlogPost, id, CancellationToken.None);
        Assert.Equal([2, 1], revisions.Select(r => r.Number));
        Assert.Equal("Retitled", revisions[0].Note);
        Assert.Equal(Editor, revisions[0].SavedBy);

        // Restoring loads v1 with the current concurrency version, so saving it succeeds and becomes v3.
        var restored = (await Blog().LoadRevisionAsync(id, 1, CancellationToken.None))!;
        Assert.Equal("Collecting fees by M-Pesa", restored.Title);
        Assert.True((await Blog().SaveAsync(restored, Editor, "Restored v1", CancellationToken.None)).IsSuccess);

        Assert.Equal(3, (await history.ListAsync(ContentTypes.BlogPost, id, CancellationToken.None))[0].Number);
        Assert.Contains("Collecting fees by M-Pesa", await Anonymous().GetStringAsync($"/blog/{slug}"), StringComparison.Ordinal);

        await Blog().DeleteAsync(id, CancellationToken.None);
        Assert.Empty(await history.ListAsync(ContentTypes.BlogPost, id, CancellationToken.None));
    }

    [Fact]
    public async Task RenamedPublishedPostRedirectsFromItsOldAddress()
    {
        var slug = Slug("old");
        var id = (await Blog().SaveAsync(NewPost(slug, published: true), Editor, null, CancellationToken.None)).Data;
        var model = (await Blog().LoadAsync(id, CancellationToken.None))!;
        model.Slug = Slug("new");
        Assert.True((await Blog().SaveAsync(model, Editor, null, CancellationToken.None)).IsSuccess);

        var response = await Anonymous().GetAsync($"/blog/{slug}");
        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.EndsWith($"/blog/{model.Slug}", response.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IndustryNeedsAProductToPublishAndShowsItsProducts()
    {
        var slug = Slug("industry");
        var model = new IndustryModel { Slug = slug, Name = "Schools", Summary = "Exams, fees and reports in one place.", IsPublished = true };
        var refused = await Industries().SaveAsync(model, Editor, null, CancellationToken.None);
        Assert.False(refused.IsSuccess);

        model.ProductSlugs = ["llaned", "llanpay"];
        model.HowWeHelpHtml = "<p>Marking in days.</p><script>alert(1)</script>";
        var saved = await Industries().SaveAsync(model, Editor, null, CancellationToken.None);
        Assert.True(saved.IsSuccess, saved.Message);

        var page = await Anonymous().GetStringAsync($"/industries/{slug}");
        Assert.Contains("Marking in days.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("alert(1)", page, StringComparison.Ordinal);
        Assert.Contains("products/llaned", page, StringComparison.Ordinal);
        Assert.Contains($"industries/{slug}", await Anonymous().GetStringAsync("/industries"), StringComparison.Ordinal);
        Assert.Contains($"/industries/{slug}</loc>", await Anonymous().GetStringAsync("/sitemap.xml"), StringComparison.Ordinal);

        Assert.Single(await factory.Services.GetRequiredService<ContentHistory>().ListAsync(ContentTypes.Industry, saved.Data, CancellationToken.None));
    }

    [Fact]
    public async Task CustomerCanApproveADraftCaseStudyThroughAPreviewLink()
    {
        var proof = ActivatorUtilities.CreateInstance<EditProof>(factory.Services);
        var slug = Slug("case");
        var saved = await proof.SaveCaseStudyAsync(new CaseStudyModel { Slug = slug, Title = "Draft story", Organisation = "Test School", Summary = "Pending approval." }, Editor, CancellationToken.None);
        Assert.True(saved.IsSuccess, saved.Message);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync($"/case-studies/{slug}")).StatusCode);

        var link = factory.Services.GetRequiredService<PreviewLinks>().Create(ContentTypes.CaseStudy, saved.Data, $"/case-studies/{slug}");
        Assert.Contains("Draft story", await Anonymous().GetStringAsync(link), StringComparison.Ordinal);
        Assert.Single(await factory.Services.GetRequiredService<ContentHistory>().ListAsync(ContentTypes.CaseStudy, saved.Data, CancellationToken.None));
    }

    [Fact]
    public async Task ProductSavesAreKeptInTheEditHistory()
    {
        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
        var id = await db.Products.Where(p => p.Slug == "llanpharm").Select(p => p.Id).SingleAsync();
        var save = ActivatorUtilities.CreateInstance<SaveProduct>(factory.Services);
        var history = factory.Services.GetRequiredService<ContentHistory>();
        var before = (await history.ListAsync(ContentTypes.Product, id, CancellationToken.None)).Count;

        var model = (await save.LoadAsync(id, CancellationToken.None))!;
        Assert.True((await save.HandleAsync(model, CancellationToken.None, Editor, "No changes")).IsSuccess);

        var revisions = await history.ListAsync(ContentTypes.Product, id, CancellationToken.None);
        Assert.Equal(before + 1, revisions.Count);
        Assert.Equal("LlanPharm", (await save.LoadRevisionAsync(id, revisions[0].Number, CancellationToken.None))!.Name);
    }

    [Theory]
    [InlineData(StaffRoles.Editor, "/admin/blog", true)]
    [InlineData(StaffRoles.Editor, "/admin/blog/new", true)]
    [InlineData(StaffRoles.Editor, "/admin/industries", true)]
    [InlineData(StaffRoles.Sales, "/admin/blog", false)]
    [InlineData(StaffRoles.Sales, "/admin/industries", false)]
    public async Task BlogAndIndustryAdminNeedTheirPermissions(string role, string path, bool allowed)
    {
        var email = $"{role.ToLowerInvariant()}@llansys.test";
        await factory.EnsureStaffAsync(email, role, twoFactorEnabled: true);

        var response = await factory.CreateClientAs(email).GetAsync(path);

        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.Redirect, response.StatusCode);
    }

    private static BlogPostModel NewPost(string slug, bool published)
    {
        return new BlogPostModel
        {
            Slug = slug,
            Title = "Collecting fees by M-Pesa",
            Summary = "How schools reconcile fee payments automatically.",
            BodyHtml = "<p>Parents pay with a paybill number and the receipt is matched to the student.</p>",
            AuthorName = "LlanSys team",
            Tags = "Schools, M-Pesa",
            IsPublished = published
        };
    }

    private static string Slug(string prefix)
    {
        return $"{prefix}-{Guid.NewGuid().ToString("N")[..8]}";
    }

    private EditBlog Blog()
    {
        return ActivatorUtilities.CreateInstance<EditBlog>(factory.Services);
    }

    private EditIndustries Industries()
    {
        return ActivatorUtilities.CreateInstance<EditIndustries>(factory.Services);
    }

    private HttpClient Anonymous()
    {
        return factory.CreateBrowserClient();
    }
}
