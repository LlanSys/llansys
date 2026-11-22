using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Shared;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Products.Public.GetProductDetail;

public sealed record ProductDetailView(
    Guid Id,
    string Slug,
    string Name,
    string Tagline,
    string Summary,
    string ProblemStatement,
    string Audience,
    string AccentColor,
    ProductStatus Status,
    string? DemoKey,
    bool TrialEnabled,
    string? SeoTitle,
    string? SeoDescription,
    IReadOnlyList<ProductFeature> Features,
    IReadOnlyList<ProductModule> Modules,
    IReadOnlyList<PricingTier> PricingTiers,
    IReadOnlyList<ProductFaq> Faqs,
    IReadOnlyList<ProductImage> Images,
    PricingDisplay PricingDisplay,
    string? LiveDemoUrl,
    string? LiveDemoNote);

public sealed class GetProductDetail(IDbContextFactory<ApplicationDBContext> contextFactory)
{
    public async Task<ProductDetailView?> HandleAsync(string slug, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Products
            .AsNoTracking()
            .Where(p => p.Slug == slug && p.Publication == PublicationStatus.Published)
            .Select(p => new ProductDetailView(
                p.Id,
                p.Slug,
                p.Name,
                p.Tagline,
                p.Summary,
                p.ProblemStatement,
                p.Audience,
                p.AccentColor,
                p.Status,
                p.DemoKey,
                p.TrialEnabled,
                p.SeoTitle,
                p.SeoDescription,
                p.Features,
                p.Modules,
                p.PricingTiers,
                p.Faqs,
                p.Images,
                p.PricingDisplay,
                p.LiveDemoUrl,
                p.LiveDemoNote))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
