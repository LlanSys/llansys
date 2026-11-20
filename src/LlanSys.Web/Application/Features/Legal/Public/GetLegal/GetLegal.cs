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
}
