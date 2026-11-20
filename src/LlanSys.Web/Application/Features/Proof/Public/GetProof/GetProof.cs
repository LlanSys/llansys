using LlanSys.Web.Domain.Features.Proof;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Proof.Public.GetProof;

public sealed record PublicTestimonial(string Quote, string PersonName, string? PersonRole, string? Organisation, string? LogoUrl);

public sealed record CaseStudyCard(string Slug, string Title, string Organisation, string? ProductSlug, string Summary, string? ImageUrl, string? ImageAlt);

/// <summary>Published social proof only. Sections using it are hidden when nothing is published.</summary>
public sealed class GetProof(IDbContextFactory<ApplicationDBContext> contextFactory)
{
    /// <param name="productSlug">Null for the home page (all), or a product's slug (that product's plus company-wide).</param>
    public async Task<IReadOnlyList<PublicTestimonial>> TestimonialsAsync(string? productSlug, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var query = db.Testimonials.AsNoTracking().Where(t => t.IsPublished);
        if (productSlug is not null)
        {
            query = query.Where(t => t.ProductSlug == productSlug || t.ProductSlug == null);
        }

        return await query.OrderBy(t => t.DisplayOrder).Take(6)
            .Select(t => new PublicTestimonial(t.Quote, t.PersonName, t.PersonRole, t.Organisation, t.LogoUrl))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CaseStudyCard>> CaseStudiesAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.CaseStudies.AsNoTracking().Where(c => c.IsPublished).OrderByDescending(c => c.PublishedAt).ToListAsync(cancellationToken);
        return [.. rows.Select(c => new CaseStudyCard(c.Slug, c.Title, c.Organisation, c.ProductSlug, c.Summary, c.Images.FirstOrDefault()?.Url, c.Images.FirstOrDefault()?.Alt))];
    }

    public async Task<CaseStudy?> CaseStudyAsync(string slug, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.CaseStudies.AsNoTracking().SingleOrDefaultAsync(c => c.Slug == slug && c.IsPublished, cancellationToken);
    }

    public async Task<bool> AnyCaseStudiesAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.CaseStudies.AnyAsync(c => c.IsPublished, cancellationToken);
    }
}
