using LlanSys.Web.Domain.Features.Legal;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Legal.Public.GetLegal;

public sealed record PublishedLegal(LegalDocumentKind Kind, int Number, string Html, DateOnly EffectiveFrom, DateTimeOffset PublishedAt);

public sealed class GetLegal(IDbContextFactory<ApplicationDBContext> contextFactory)
{
    /// <summary>The latest published version, or null while the document is still being finalised.</summary>
    public async Task<PublishedLegal?> CurrentAsync(LegalDocumentKind kind, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.LegalDocuments.AsNoTracking()
            .Where(d => d.Kind == kind)
            .SelectMany(d => d.Revisions)
            .OrderByDescending(r => r.Number)
            .Select(r => new PublishedLegal(kind, r.Number, r.Html, r.EffectiveFrom, r.PublishedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Effective date of the latest published version of each document that has one.</summary>
    public async Task<IReadOnlyDictionary<LegalDocumentKind, DateOnly>> PublishedAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.LegalDocuments.AsNoTracking()
            .Where(d => d.Revisions.Any())
            .Select(d => new { d.Kind, Effective = d.Revisions.OrderByDescending(r => r.Number).Select(r => r.EffectiveFrom).First() })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Kind, r => r.Effective);
    }

    /// <summary>Latest published revision number per kind (0 when not yet published), for acceptance records.</summary>
    public static async Task<int> CurrentNumberAsync(ApplicationDBContext db, LegalDocumentKind kind, CancellationToken cancellationToken)
    {
        return await db.LegalDocuments.AsNoTracking()
            .Where(d => d.Kind == kind)
            .SelectMany(d => d.Revisions)
            .MaxAsync(r => (int?)r.Number, cancellationToken) ?? 0;
    }
}
