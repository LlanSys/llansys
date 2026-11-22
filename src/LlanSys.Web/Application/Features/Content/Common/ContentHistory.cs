using System.Text.Json;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Content.Common;

public sealed record RevisionSummary(int Number, string Label, string? Note, string SavedBy, DateTimeOffset SavedAt);

/// <summary>
/// Edit history for content editors. Every successful save stores the editor model as it now is; staff can load any
/// earlier copy back into the editor and save it again (which itself becomes a new revision; nothing is overwritten).
/// </summary>
public sealed class ContentHistory(IDbContextFactory<ApplicationDBContext> contextFactory, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task RecordAsync<TModel>(string contentType, Guid contentId, TModel model, string label, string? note, string actor, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var last = await db.ContentRevisions.Where(r => r.ContentType == contentType && r.ContentId == contentId)
            .MaxAsync(r => (int?)r.Number, cancellationToken) ?? 0;

        db.ContentRevisions.Add(ContentRevision.Create(contentType, contentId, last + 1, JsonSerializer.Serialize(model, Json), label, note, actor, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);

        await db.ContentRevisions
            .Where(r => r.ContentType == contentType && r.ContentId == contentId && r.Number <= last + 1 - ContentRevision.KeepPerItem)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RevisionSummary>> ListAsync(string contentType, Guid contentId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.ContentRevisions.AsNoTracking()
            .Where(r => r.ContentType == contentType && r.ContentId == contentId)
            .OrderByDescending(r => r.Number)
            .Select(r => new RevisionSummary(r.Number, r.Label, r.Note, r.SavedBy, r.SavedAt))
            .ToListAsync(cancellationToken);
    }

    /// <summary>The editor model saved in that revision, or null if it no longer exists.</summary>
    public async Task<TModel?> LoadAsync<TModel>(string contentType, Guid contentId, int number, CancellationToken cancellationToken)
        where TModel : class
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var snapshot = await db.ContentRevisions.AsNoTracking()
            .Where(r => r.ContentType == contentType && r.ContentId == contentId && r.Number == number)
            .Select(r => r.Snapshot)
            .SingleOrDefaultAsync(cancellationToken);
        return snapshot is null ? null : JsonSerializer.Deserialize<TModel>(snapshot, Json);
    }

    public static async Task DeleteAllAsync(ApplicationDBContext db, string contentType, Guid contentId, CancellationToken cancellationToken)
    {
        await db.ContentRevisions.Where(r => r.ContentType == contentType && r.ContentId == contentId).ExecuteDeleteAsync(cancellationToken);
    }
}
