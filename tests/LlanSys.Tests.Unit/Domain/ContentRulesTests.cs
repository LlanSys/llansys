using LlanSys.Web.Domain.Features.Legal;
using LlanSys.Web.Domain.Features.Media;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Features.Proof;

namespace LlanSys.Tests.Unit.Domain;

public sealed class ContentRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void LegalVersionsAreNumberedAndNeverChange()
    {
        var doc = LegalDocument.Create(LegalDocumentKind.Privacy);

        Assert.Null(doc.Publish("First", new DateOnly(2026, 12, 1), "a", Now));

        doc.SaveDraft("<p>v1</p>", "a", Now);
        var first = doc.Publish("First version", new DateOnly(2026, 12, 1), "a", Now);
        doc.SaveDraft("<p>v2</p>", "b", Now);
        var second = doc.Publish("Added cookies section", new DateOnly(2027, 1, 1), "b", Now);

        Assert.Equal(1, first!.Number);
        Assert.Equal(2, second!.Number);
        Assert.Equal("<p>v1</p>", first.Html);
        Assert.Same(second, doc.Current);
    }

    [Fact]
    public void PublishingNeedsAChangeSummary()
    {
        var doc = LegalDocument.Create(LegalDocumentKind.Terms);
        doc.SaveDraft("<p>text</p>", "a", Now);

        Assert.Null(doc.Publish(" ", new DateOnly(2026, 12, 1), "a", Now));
    }

    [Fact]
    public void TestimonialsAndCaseStudiesNeedConsentToPublish()
    {
        var testimonial = Testimonial.Create();
        var study = CaseStudy.Create();

        Assert.False(testimonial.SetPublished(true));
        Assert.False(study.SetPublished(true, Now));
        Assert.False(testimonial.IsPublished);

        testimonial.Consent = new ConsentRecord(true, "Email 12 Jan", "a", Now);
        study.Consent = testimonial.Consent;

        Assert.True(testimonial.SetPublished(true));
        Assert.True(study.SetPublished(true, Now));
        Assert.Equal(Now, study.PublishedAt);
    }

    [Fact]
    public void ProductImagesNeedAltTextAndHaveExactlyOneHero()
    {
        var product = Product.Create("llanpos", "LlanPOS", "t", "s", "p", "a", "#000000", "i", ProductStatus.Beta, 1, null, true, Now);

        Assert.Throws<ArgumentException>(() => product.SetImages([new ProductImage(Guid.NewGuid(), "/media/a.webp", " ", null, false)]));

        product.SetImages([Image(false), Image(false), Image(false)]);
        Assert.Equal([true, false, false], product.Images.Select(i => i.IsHero));

        product.SetImages([Image(false), Image(true), Image(true)]);
        Assert.Equal([false, true, false], product.Images.Select(i => i.IsHero));

        Assert.Throws<ArgumentException>(() => product.SetImages(Enumerable.Range(0, Product.MaxImages + 1).Select(_ => Image(false))));
    }

    [Fact]
    public void AnUploadBelongsToOneOwnerOnly()
    {
        var file = MediaFile.Uploaded("2026/11/a.webp", "image/webp", 10, 10, 100, "a", Now);
        var owner = Guid.NewGuid();

        Assert.True(file.IsPending);
        Assert.True(file.AttachTo("product", owner));
        Assert.True(file.AttachTo("product", owner));
        Assert.False(file.AttachTo("product", Guid.NewGuid()));
        Assert.False(file.AttachTo("case-study", owner));

        file.Release(Now);
        Assert.False(file.IsPending);
        Assert.Equal(Now, file.ReleasedAt);
    }

    private static ProductImage Image(bool hero)
    {
        return new(Guid.NewGuid(), "/media/x.webp", "Screenshot", null, hero);
    }
}
