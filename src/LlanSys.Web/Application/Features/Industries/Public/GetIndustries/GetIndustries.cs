using LlanSys.Web.Application.Features.Content.Common;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Domain.Features.Industries;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Industries.Public.GetIndustries;

public sealed record IndustryCard(string Slug, string Name, string Summary, string? ImageUrl, string? ImageAlt);

/// <summary>Published industries only, unless the request carries a valid preview link for that industry.</summary>
public sealed class GetIndustries(IDbContextFactory<ApplicationDBContext> contextFactory, PreviewLinks previews)
{
    public async Task<IReadOnlyList<IndustryCard>> ListAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Industries.AsNoTracking().Where(i => i.IsPublished).OrderBy(i => i.DisplayOrder).ThenBy(i => i.Name).ToListAsync(cancellationToken);
        return [.. rows.Select(i => new IndustryCard(i.Slug, i.Name, i.Summary, i.Images.FirstOrDefault()?.Url, i.Images.FirstOrDefault()?.Alt))];
    }

    /// <summary>Published industries that recommend this product (for the product page).</summary>
    public async Task<IReadOnlyList<IndustryCard>> ForProductAsync(string productSlug, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Industries.AsNoTracking().Where(i => i.IsPublished && i.ProductSlugs.Contains(productSlug))
            .OrderBy(i => i.DisplayOrder)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(i => new IndustryCard(i.Slug, i.Name, i.Summary, null, null))];
    }

    public async Task<(Industry Industry, bool IsPreview)?> IndustryAsync(string slug, string? previewToken, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var item = await db.Industries.AsNoTracking().SingleOrDefaultAsync(i => i.Slug == slug, cancellationToken);
        if (item is null)
        {
            return null;
        }

        var preview = previews.IsValid(previewToken, ContentTypes.Industry, item.Id);
        return item.IsPublished || preview ? (item, preview) : null;
    }
}
