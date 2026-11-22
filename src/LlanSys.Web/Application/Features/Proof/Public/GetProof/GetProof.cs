using LlanSys.Web.Application.Features.Content.Common;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Domain.Features.Proof;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Proof.Public.GetProof;

public sealed record PublicTestimonial(string Quote, string PersonName, string? PersonRole, string? Organisation, string? LogoUrl);

public sealed record CaseStudyCard(string Slug, string Title, string Organisation, string? ProductSlug, string Summary, string? ImageUrl, string? ImageAlt);

/// <summary>Published social proof only. Sections using it are hidden when nothing is published.</summary>
public sealed class GetProof(IDbContextFactory<ApplicationDBContext> contextFactory, PreviewLinks previews)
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

    /// <summary>A published case study, or a draft opened with a valid preview link (e.g. for the customer to approve).</summary>
    public async Task<(CaseStudy Study, bool IsPreview)?> CaseStudyAsync(string slug, string? previewToken, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var study = await db.CaseStudies.AsNoTracking().SingleOrDefaultAsync(c => c.Slug == slug, cancellationToken);
        if (study is null)
        {
            return null;
        }

        var preview = previews.IsValid(previewToken, ContentTypes.CaseStudy, study.Id);
        return study.IsPublished || preview ? (study, preview) : null;
    }

    public async Task<bool> AnyCaseStudiesAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.CaseStudies.AnyAsync(c => c.IsPublished, cancellationToken);
    }
}
