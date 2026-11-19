using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Shared;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Products.Public.GetProducts;

public sealed record ProductCard(string Slug, string Name, string Tagline, string Summary, string AccentColor, string Icon, ProductStatus Status, bool HasDemo);

public sealed class GetProducts(IDbContextFactory<ApplicationDBContext> contextFactory)
{
    public async Task<IReadOnlyList<ProductCard>> HandleAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Products
            .AsNoTracking()
            .Where(p => p.Publication == PublicationStatus.Published)
            .OrderBy(p => p.DisplayOrder)
            .Select(p => new ProductCard(p.Slug, p.Name, p.Tagline, p.Summary, p.AccentColor, p.Icon, p.Status, p.DemoKey != null))
            .ToListAsync(cancellationToken);
    }
}
