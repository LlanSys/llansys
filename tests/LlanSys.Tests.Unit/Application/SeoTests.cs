using LlanSys.Web.Application.Features.Company.Public.GetCompany;
using LlanSys.Web.Application.Features.Products.Public.GetProductDetail;
using LlanSys.Web.Application.Features.Seo.Common;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Features.Seo;
using LlanSys.Web.Infrastructure.Features.Seo;
using SkiaSharp;

namespace LlanSys.Tests.Unit.Application;

public sealed class SeoTests
{
    private const string Origin = "https://www.llansys.test";

    [Theory]
    [InlineData(PricingDisplay.ShowPrices, true)]
    [InlineData(PricingDisplay.TalkToUs, false)]
    [InlineData(PricingDisplay.ConfirmedAtLaunch, false)]
    public void PricesAreOnlyDescribedToSearchEnginesWhenShownAsFinal(PricingDisplay display, bool expectOffers)
    {
        var app = SchemaOrg.SoftwareApplication(Origin, Product(display));

        Assert.Equal(expectOffers, app.ContainsKey("offers"));
        Assert.Equal("BusinessApplication", app["applicationCategory"]);
        Assert.Equal($"{Origin}/og/product/llanpos.png", app["image"]);
    }

    [Fact]
    public void FaqDataOnlyWhenThereAreFaqs()
    {
        Assert.Null(SchemaOrg.FaqPage([]));
        Assert.NotNull(SchemaOrg.FaqPage([new ProductFaq("Q?", "A.")]));
    }

    [Fact]
    public void OrganisationLeavesOutDetailsThatWereNotEntered()
    {
        var org = SchemaOrg.Organization(Origin, PublicCompanyDetails.Empty);

        Assert.Equal("LlanSys", org["name"]);
        Assert.False(org.ContainsKey("telephone"));
        Assert.False(org.ContainsKey("address"));
        Assert.False(org.ContainsKey("sameAs"));
    }

    [Theory]
    [InlineData("/Case-Studies/Old-Slug/", "/case-studies/old-slug")]
    [InlineData("case-studies/x", "/case-studies/x")]
    public void RedirectPathsAreNormalised(string input, string expected)
    {
        Assert.Equal(expected, PageRedirect.Normalise(input));
    }

    [Fact]
    public void ShareImagesAreFullSizePngsWithTheBundledFont()
    {
        using var renderer = new ShareImageRenderer();

        var png = renderer.Render("LlanEd", "Mark a stack of scripts in an evening, not a week.", "#7c3aed", "www.llansys.test");

        using var bitmap = SKBitmap.Decode(png);
        Assert.Equal((ShareImageRenderer.Width, ShareImageRenderer.Height), (bitmap.Width, bitmap.Height));

        // Text was drawn: some pixels are near-white on the dark background.
        var white = 0;
        for (var x = 80; x < 600; x += 3)
        {
            for (var y = 180; y < 300; y += 3)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.Red > 230 && c.Green > 230 && c.Blue > 230)
                {
                    white++;
                }
            }
        }

        Assert.True(white > 50, "Expected title text in the image.");
    }

    private static ProductDetailView Product(PricingDisplay display)
    {
        return new(
            Guid.NewGuid(),
            "llanpos",
            "LlanPOS",
            "Tagline",
            "Summary",
            "Problem",
            "Shops",
            "#ea580c",
            ProductStatus.Beta,
            null,
            true,
            null,
            null,
            [],
            [],
            [new PricingTier("Single till", 1500m, "per month", "d", [], false), new PricingTier("Chain", null, "custom", "d", [], false)],
            [],
            [],
            display,
            null,
            null);
    }
}
