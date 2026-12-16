using LlanSys.Web.Application.Features.Company.Public.GetCompany;
using LlanSys.Web.Application.Features.Legal.Admin.EditLegal;
using LlanSys.Web.Domain.Features.Legal;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Infrastructure.Features.Pdf;

namespace LlanSys.Web.Application.Features.Legal.Public.GetLegal;

/// <summary>
/// PDF downloads of legal documents: /legal-pdf/{slug} for the published version (anyone) and
/// /admin/legal-pdf/{slug} for the current draft with a DRAFT watermark (content editors only).
/// </summary>
public static class LegalPdfEndpoints
{
    public static void MapLegalPdfEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/legal-pdf/{**slug}",
            async (string slug, GetLegal query, GetCompany company, LegalPdfRenderer renderer, IConfiguration configuration, TimeProvider clock, CancellationToken ct) =>
            {
                if (FromSlug(slug) is not { } kind || await query.CurrentAsync(kind, ct) is not { } published)
                {
                    return Results.NotFound();
                }

                var legalName = (await company.DetailsAsync(ct)).LegalName;
                var content = new LegalPdfContent(LegalDocument.Title(kind), published.Html, legalName, Url(configuration, kind), published.Number, published.EffectiveFrom, IsDraft: false, clock.GetUtcNow());
                var pdf = renderer.Render(content);
                return Results.File(pdf, "application/pdf", $"llansys-{FileSlug(kind)}-v{published.Number}.pdf");
            });

        endpoints.MapGet(
            "/admin/legal-pdf/{**slug}",
            async (string slug, EditLegal operations, GetCompany company, LegalPdfRenderer renderer, IConfiguration configuration, TimeProvider clock, CancellationToken ct) =>
            {
                if (FromSlug(slug) is not { } kind)
                {
                    return Results.NotFound();
                }

                var draft = (await operations.LoadAsync(kind, ct)).DraftHtml;
                if (string.IsNullOrWhiteSpace(draft))
                {
                    return Results.NotFound();
                }

                var legalName = (await company.DetailsAsync(ct)).LegalName;
                var content = new LegalPdfContent(LegalDocument.Title(kind), draft, legalName, Url(configuration, kind), null, null, IsDraft: true, clock.GetUtcNow());
                var pdf = renderer.Render(content);
                return Results.File(pdf, "application/pdf", $"llansys-{FileSlug(kind)}-draft.pdf");
            })
            .RequireAuthorization(StaffPolicies.EditContent);
    }

    private static LegalDocumentKind? FromSlug(string slug)
    {
        var normalised = slug.Trim('/').ToLowerInvariant();
        foreach (var kind in Enum.GetValues<LegalDocumentKind>())
        {
            if (LegalDocument.Slug(kind) == normalised)
            {
                return kind;
            }
        }

        return null;
    }

    private static string FileSlug(LegalDocumentKind kind)
    {
        return LegalDocument.Slug(kind).Replace('/', '-');
    }

    private static string Url(IConfiguration configuration, LegalDocumentKind kind)
    {
        return $"{(configuration["PublicSite:PublicOrigin"] ?? "https://llansys.com").TrimEnd('/')}/{LegalDocument.Slug(kind)}";
    }
}
