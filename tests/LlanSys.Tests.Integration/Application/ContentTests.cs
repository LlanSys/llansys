using System.Net;
using LlanSys.Tests.Integration.Infrastructure;
using LlanSys.Web.Application.Features.Company.Admin.EditCompany;
using LlanSys.Web.Application.Features.Legal.Admin.EditLegal;
using LlanSys.Web.Application.Features.Media.Common;
using LlanSys.Web.Application.Features.Products.Admin.SaveProduct;
using LlanSys.Web.Application.Features.Proof.Admin.EditProof;
using LlanSys.Web.Domain.Features.Legal;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace LlanSys.Tests.Integration.Application;

/// <summary>Phase 4 content: uploads owned by their item, company details, About, legal versions, social proof.</summary>
[Collection(WebTestGroup.Name)]
public sealed class ContentTests(LlanSysWebFactory factory)
{
    [Fact]
    public async Task ProductScreenshotIsPrivateUntilSavedThenPublicThenDeletedWhenRemoved()
    {
        var uploaded = await UploadAsync(1200, 800);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync(uploaded.Url)).StatusCode);

        // Attach it to a product and make it the hero image.
        var id = await ProductIdAsync("llansacco");
        var model = await LoadProductAsync(id);
        model.Images = [new ProductEditorModel.ImageRow { MediaId = uploaded.Id, Url = uploaded.Url, Alt = "Member list screen", IsHero = true }];
        Assert.True((await SaveProductAsync(model)).IsSuccess);

        var image = await Anonymous().GetAsync(uploaded.Url);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/webp", image.Content.Headers.ContentType!.MediaType);
        Assert.Contains("immutable", image.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.Contains($"src=\"{uploaded.Url}\" alt=\"Member list screen\"", await Anonymous().GetStringAsync("/products/llansacco"), StringComparison.Ordinal);

        // Remove it: the file is released, no longer served, and the cleanup deletes it from storage.
        model = await LoadProductAsync(id);
        model.Images = [];
        Assert.True((await SaveProductAsync(model)).IsSuccess);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync(uploaded.Url)).StatusCode);

        await factory.WithScopeAsync(sp => sp.GetRequiredService<MediaCleanup>().RunAsync(CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(LlanSysWebFactory.MediaFolder, uploaded.Url["/media/".Length..])));
    }

    [Fact]
    public async Task AbandonedUploadsAreCleanedUpAfterADay()
    {
        var uploaded = await UploadAsync(400, 300);
        await factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            return await db.MediaFiles.Where(m => m.Id == uploaded.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.CreatedAt, DateTimeOffset.UtcNow.AddDays(-2)));
        });

        await factory.WithScopeAsync(sp => sp.GetRequiredService<MediaCleanup>().RunAsync(CancellationToken.None));

        var stillThere = await factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            return await db.MediaFiles.AnyAsync(m => m.Id == uploaded.Id);
        });
        Assert.False(stillThere);
    }

    [Fact]
    public async Task NonImagesAreRejectedOnUpload()
    {
        using var fake = new MemoryStream("<svg><script>alert(1)</script></svg>"u8.ToArray());

        var result = await factory.WithScopeAsync(sp => sp.GetRequiredService<MediaUploads>().UploadImageAsync(fake, ImageProfile.Photo, "test", CancellationToken.None));

        Assert.Equal("media.invalid", result.Error!.Code);
    }

    [Fact]
    public async Task AnUploadCannotBeStolenByAnotherItem()
    {
        var uploaded = await UploadAsync(400, 300);
        var first = await LoadProductAsync(await ProductIdAsync("llanpharm"));
        first.Images = [new ProductEditorModel.ImageRow { MediaId = uploaded.Id, Url = uploaded.Url, Alt = "Stock screen" }];
        Assert.True((await SaveProductAsync(first)).IsSuccess);

        var second = await LoadProductAsync(await ProductIdAsync("llanhealth"));
        second.Images = [new ProductEditorModel.ImageRow { MediaId = uploaded.Id, Url = uploaded.Url, Alt = "Borrowed" }];

        Assert.Equal("product.media", (await SaveProductAsync(second)).Error!.Code);
    }

    [Fact]
    public async Task TalkToUsPricingHidesThePrices()
    {
        var model = await LoadProductAsync(await ProductIdAsync("llanassure"));
        model.PricingDisplay = PricingDisplay.TalkToUs;
        Assert.True((await SaveProductAsync(model)).IsSuccess);

        var html = await Anonymous().GetStringAsync("/products/llanassure");

        Assert.Contains("Talk to us about pricing", html, StringComparison.Ordinal);
        Assert.DoesNotContain("KES 1,500", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CompanyDetailsAppearInTheFooterAndStoryIsSanitised()
    {
        var details = await Company().LoadDetailsAsync(CancellationToken.None);
        details.Phone = "0700 000 111";
        details.Email = "hello@llansys.test";
        details.SocialLinks["LinkedIn"] = "https://www.linkedin.com/company/llansys-test";
        Assert.True((await Company().SaveDetailsAsync(details, CancellationToken.None)).IsSuccess);

        var profile = await Company().LoadProfileAsync(CancellationToken.None);
        profile.StoryHtml = "<h2>How we started</h2><p>In Nairobi.</p><script>alert(1)</script>";
        Assert.True((await Company().SaveProfileAsync(profile, CancellationToken.None)).IsSuccess);

        var home = await Anonymous().GetStringAsync("/");
        var about = await Anonymous().GetStringAsync("/about");

        Assert.Contains("0700 000 111", home, StringComparison.Ordinal);
        Assert.Contains("https://www.linkedin.com/company/llansys-test", home, StringComparison.Ordinal);
        Assert.Contains("<h2>How we started</h2>", about, StringComparison.Ordinal);
        Assert.DoesNotContain("alert(1)", about, StringComparison.Ordinal);
        Assert.Contains("Team profiles: coming soon", about, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InsecureLinksAreRefused()
    {
        var details = await Company().LoadDetailsAsync(CancellationToken.None);
        details.SocialLinks["Facebook"] = "javascript:alert(1)";

        Assert.Equal("company.links", (await Company().SaveDetailsAsync(details, CancellationToken.None)).Error!.Code);
    }

    [Fact]
    public async Task LegalPagesShowBeingFinalisedUntilPublishedThenTheCurrentVersion()
    {
        var before = await Anonymous().GetStringAsync("/cookies");
        Assert.Contains("This document: coming soon.", before, StringComparison.Ordinal);
        Assert.Contains("noindex", before, StringComparison.Ordinal);

        var legal = ActivatorUtilities.CreateInstance<EditLegal>(factory.Services);
        var view = await legal.LoadAsync(LegalDocumentKind.Cookies, CancellationToken.None);
        Assert.True((await legal.PublishAsync(LegalDocumentKind.Cookies, view.Version, "<p>We use essential cookies only.</p>", "First version", new DateOnly(2026, 12, 1), "editor@llansys.test", CancellationToken.None)).IsSuccess);
        view = await legal.LoadAsync(LegalDocumentKind.Cookies, CancellationToken.None);
        Assert.True((await legal.PublishAsync(LegalDocumentKind.Cookies, view.Version, "<p>We use essential and analytics cookies.</p>", "Added analytics", new DateOnly(2027, 1, 1), "editor@llansys.test", CancellationToken.None)).IsSuccess);

        var after = await Anonymous().GetStringAsync("/cookies");
        Assert.Contains("Version 2", after, StringComparison.Ordinal);
        Assert.Contains("essential and analytics cookies", after, StringComparison.Ordinal);
        Assert.DoesNotContain("noindex", after, StringComparison.Ordinal);
        Assert.Equal(2, (await legal.LoadAsync(LegalDocumentKind.Cookies, CancellationToken.None)).Revisions.Count);
    }

    [Fact]
    public async Task AddendaPublishAtNestedSlugsAndDownloadAsPdf()
    {
        var legal = ActivatorUtilities.CreateInstance<EditLegal>(factory.Services);
        var view = await legal.LoadAsync(LegalDocumentKind.PaymentsAddendum, CancellationToken.None);
        Assert.True((await legal.PublishAsync(LegalDocumentKind.PaymentsAddendum, view.Version, "<p>Client money goes to your own accounts.</p>", "First version", new DateOnly(2026, 12, 1), "editor@llansys.test", CancellationToken.None)).IsSuccess);

        var page = await Anonymous().GetStringAsync("/legal/payments");
        Assert.Contains("Client money goes to your own accounts.", page, StringComparison.Ordinal);
        Assert.Contains("legal-pdf/legal/payments", page, StringComparison.Ordinal);

        var pdf = await Anonymous().GetAsync("/legal-pdf/legal/payments");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.Equal("llansys-legal-payments-v1.pdf", pdf.Content.Headers.ContentDisposition?.FileNameStar ?? pdf.Content.Headers.ContentDisposition?.FileName);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync(), 0, 4), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync("/legal-pdf/legal/children")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync("/legal-pdf/not-a-document")).StatusCode);

        var index = await Anonymous().GetStringAsync("/legal");
        Assert.Contains("Payments and collections addendum", index, StringComparison.Ordinal);

        var draft = await Anonymous().GetAsync("/admin/legal-pdf/legal/payments");
        Assert.NotEqual("application/pdf", draft.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task SocialProofNeedsConsentAndOnlyThenAppears()
    {
        var proof = ActivatorUtilities.CreateInstance<EditProof>(factory.Services);
        var quote = $"LlanEd cut our marking time in half {Guid.NewGuid():N}";
        var testimonial = new TestimonialModel { Quote = quote, PersonName = "Test Lecturer", IsPublished = true };

        Assert.Equal("proof.consent", (await proof.SaveTestimonialAsync(testimonial, "editor@llansys.test", CancellationToken.None)).Error!.Code);
        Assert.DoesNotContain(quote, await Anonymous().GetStringAsync("/"), StringComparison.Ordinal);

        testimonial.ConsentReceived = true;
        testimonial.ConsentNote = "Signed form on file";
        Assert.True((await proof.SaveTestimonialAsync(testimonial, "editor@llansys.test", CancellationToken.None)).IsSuccess);
        Assert.Contains(quote, await Anonymous().GetStringAsync("/"), StringComparison.Ordinal);

        var slug = $"case-{Guid.NewGuid().ToString("N")[..8]}";
        var study = new CaseStudyModel { Slug = slug, Title = "Faster marking", Organisation = "Test College", Summary = "Marking in days, not weeks.", ResultsHtml = "<p>Half the time.</p>" };
        var saved = await proof.SaveCaseStudyAsync(study, "editor@llansys.test", CancellationToken.None);
        Assert.True(saved.IsSuccess, saved.Message);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync($"/case-studies/{slug}")).StatusCode);

        study = (await proof.LoadCaseStudyAsync(saved.Data, CancellationToken.None))!;
        study.ConsentReceived = true;
        study.IsPublished = true;
        Assert.True((await proof.SaveCaseStudyAsync(study, "editor@llansys.test", CancellationToken.None)).IsSuccess);
        Assert.Contains("Half the time.", await Anonymous().GetStringAsync($"/case-studies/{slug}"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(StaffRoles.Editor, "/admin/company", true)]
    [InlineData(StaffRoles.Editor, "/admin/legal", true)]
    [InlineData(StaffRoles.Editor, "/admin/testimonials", true)]
    [InlineData(StaffRoles.Editor, "/admin/case-studies", true)]
    [InlineData(StaffRoles.Sales, "/admin/company", false)]
    [InlineData(StaffRoles.Sales, "/admin/legal", false)]
    public async Task ContentPagesNeedContentPermission(string role, string path, bool allowed)
    {
        var email = $"{role.ToLowerInvariant()}@llansys.test";
        await factory.EnsureStaffAsync(email, role, twoFactorEnabled: true);

        var response = await factory.CreateClientAs(email).GetAsync(path);

        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.Redirect, response.StatusCode);
    }

    private HttpClient Anonymous()
    {
        return factory.CreateBrowserClient();
    }

    private EditCompany Company()
    {
        return ActivatorUtilities.CreateInstance<EditCompany>(factory.Services);
    }

    private Task<UploadedImage> UploadAsync(int width, int height)
    {
        return factory.WithScopeAsync(async sp =>
        {
            using var bitmap = new SKBitmap(width, height);
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Teal);
            }

            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = new MemoryStream(data.ToArray());
            var result = await sp.GetRequiredService<MediaUploads>().UploadImageAsync(stream, ImageProfile.Screenshot, "editor@llansys.test", CancellationToken.None);
            Assert.True(result.IsSuccess, result.Message);
            return result.Data!;
        });
    }

    private Task<Guid> ProductIdAsync(string slug)
    {
        return factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            return await db.Products.Where(p => p.Slug == slug).Select(p => p.Id).SingleAsync();
        });
    }

    private Task<ProductEditorModel> LoadProductAsync(Guid id)
    {
        return factory.WithScopeAsync(async sp => (await sp.GetRequiredService<SaveProduct>().LoadAsync(id, CancellationToken.None))!);
    }

    private Task<Web.SharedKernel.Responses.AppResponse<ProductEditorModel>> SaveProductAsync(ProductEditorModel model)
    {
        return factory.WithScopeAsync(sp => sp.GetRequiredService<SaveProduct>().HandleAsync(model, CancellationToken.None));
    }
}
