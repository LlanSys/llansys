using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Shared;

namespace LlanSys.Tests.Unit.Domain;

public sealed class ProductTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("llanpay", true)]
    [InlineData("llan-pay-2", true)]
    [InlineData("LlanPay", false)]
    [InlineData("-llanpay", false)]
    [InlineData("llanpay-", false)]
    [InlineData("llan pay", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void SlugRules(string? slug, bool valid)
    {
        Assert.Equal(valid, ProductRules.IsValidSlug(slug));
    }

    [Fact]
    public void CreateRejectsInvalidSlug()
    {
        Assert.Throws<ArgumentException>(() => Create("Bad Slug", ProductStatus.Beta, trialEnabled: true));
    }

    [Fact]
    public void NewProductsStartAsDraft()
    {
        var product = Create("llanpay", ProductStatus.Beta, trialEnabled: true);

        Assert.Equal(PublicationStatus.Draft, product.Publication);
        Assert.True(product.TrialEnabled);
    }

    [Fact]
    public void ComingSoonProductsCannotOfferTrialsOnCreate()
    {
        var product = Create("llanhealth", ProductStatus.ComingSoon, trialEnabled: true);

        Assert.False(product.TrialEnabled);
    }

    [Fact]
    public void ComingSoonProductsCannotOfferTrialsOnUpdate()
    {
        var product = Create("llanpos", ProductStatus.Beta, trialEnabled: true);

        product.UpdateDetails(
            "LlanPOS",
            "t",
            "s",
            "p",
            "a",
            "#000000",
            ProductStatus.ComingSoon,
            1,
            null,
            trialEnabled: true,
            null,
            null,
            PublicationStatus.Published,
            Now);

        Assert.False(product.TrialEnabled);
    }

    [Fact]
    public void UpdateTrimsTextAndClearsBlankOptionalFields()
    {
        var product = Create("llanpos", ProductStatus.Beta, trialEnabled: true);

        product.UpdateDetails(
            "  LlanPOS  ",
            " tag ",
            "s",
            "p",
            "a",
            "#000000",
            ProductStatus.Available,
            2,
            "  ",
            true,
            "  ",
            "",
            PublicationStatus.Published,
            Now);

        Assert.Equal("LlanPOS", product.Name);
        Assert.Equal("tag", product.Tagline);
        Assert.Null(product.DemoKey);
        Assert.Null(product.SeoTitle);
        Assert.Null(product.SeoDescription);
        Assert.Equal(PublicationStatus.Published, product.Publication);
    }

    private static Product Create(string slug, ProductStatus status, bool trialEnabled)
    {
        return Product.Create(
            slug,
            "Name",
            "Tagline",
            "Summary",
            "Problem",
            "Audience",
            "#2563eb",
            "icon",
            status,
            1,
            null,
            trialEnabled,
            Now);
    }
}
