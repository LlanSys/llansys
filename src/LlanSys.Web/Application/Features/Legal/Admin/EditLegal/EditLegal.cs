using LlanSys.Web.Domain.Features.Legal;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using LlanSys.Web.SharedKernel.RichText;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Legal.Admin.EditLegal;

public sealed record LegalSummary(LegalDocumentKind Kind, string Title, int? PublishedVersion, DateOnly? EffectiveFrom, bool HasUnpublishedDraft);

public sealed record LegalEditorView(
    LegalDocumentKind Kind,
    uint Version,
    string? DraftHtml,
    DateTimeOffset? DraftUpdatedAt,
    string? DraftUpdatedBy,
    IReadOnlyList<LegalRevisionView> Revisions);

public sealed record LegalRevisionView(int Number, string Html, string ChangeSummary, DateOnly EffectiveFrom, string PublishedBy, DateTimeOffset PublishedAt);

/// <summary>Legal pages: edit a draft, publish it as a new numbered version. Published versions never change.</summary>
public sealed class EditLegal(IDbContextFactory<ApplicationDBContext> contextFactory, TimeProvider clock)
{
    public async Task<IReadOnlyList<LegalSummary>> ListAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var docs = await db.LegalDocuments.AsNoTracking().Include(d => d.Revisions).ToListAsync(cancellationToken);
        return [.. Enum.GetValues<LegalDocumentKind>().Select(kind =>
        {
            var doc = docs.SingleOrDefault(d => d.Kind == kind);
            var current = doc?.Current;
            var draftChanged = doc?.DraftHtml is { Length: > 0 } draft && draft != current?.Html;
            return new LegalSummary(kind, LegalDocument.Title(kind), current?.Number, current?.EffectiveFrom, draftChanged);
        })];
    }

    public async Task<LegalEditorView> LoadAsync(LegalDocumentKind kind, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var doc = await db.LegalDocuments.AsNoTracking().Include(d => d.Revisions).SingleOrDefaultAsync(d => d.Kind == kind, cancellationToken);
        return new LegalEditorView(
            kind,
            doc?.Version ?? 0,
            doc?.DraftHtml ?? doc?.Current?.Html,
            doc?.DraftUpdatedAt,
            doc?.DraftUpdatedBy,
            [.. (doc?.Revisions ?? []).OrderByDescending(r => r.Number)
                .Select(r => new LegalRevisionView(r.Number, r.Html, r.ChangeSummary, r.EffectiveFrom, r.PublishedBy, r.PublishedAt))]);
    }

    public async Task<AppResponse<bool>> SaveDraftAsync(LegalDocumentKind kind, uint version, string? html, string actor, CancellationToken cancellationToken)
    {
        if ((html?.Length ?? 0) > RichTextSanitizer.MaxLength)
        {
            return AppResponses.Failure<bool>(new("legal.too_long", "This document is too long."));
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var doc = await LoadOrCreateAsync(db, kind, version, cancellationToken);
        doc.SaveDraft(RichTextSanitizer.Sanitize(html), actor, clock.GetUtcNow());
        return await SaveAsync(db, "Draft saved.", cancellationToken);
    }

    public async Task<AppResponse<bool>> PublishAsync(LegalDocumentKind kind, uint version, string? html, string changeSummary, DateOnly effectiveFrom, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(changeSummary) || changeSummary.Length > 500)
        {
            return AppResponses.Failure<bool>(new("legal.summary", "Describe what changed in this version (up to 500 characters)."));
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var doc = await LoadOrCreateAsync(db, kind, version, cancellationToken);
        var now = clock.GetUtcNow();
        doc.SaveDraft(RichTextSanitizer.Sanitize(html), actor, now);
        if (doc.Publish(changeSummary, effectiveFrom, actor, now) is not { } revision)
        {
            return AppResponses.Failure<bool>(new("legal.empty", "Write the document before publishing it."));
        }

        db.Add(revision);
        return await SaveAsync(db, $"Version {revision.Number} published.", cancellationToken);
    }

    private static async Task<LegalDocument> LoadOrCreateAsync(ApplicationDBContext db, LegalDocumentKind kind, uint version, CancellationToken cancellationToken)
    {
        var doc = await db.LegalDocuments.Include(d => d.Revisions).SingleOrDefaultAsync(d => d.Kind == kind, cancellationToken);
        if (doc is null)
        {
            doc = LegalDocument.Create(kind);
            db.LegalDocuments.Add(doc);
        }
        else
        {
            db.Entry(doc).Property(d => d.Version).OriginalValue = version;
        }

        return doc;
    }

    private static async Task<AppResponse<bool>> SaveAsync(ApplicationDBContext db, string message, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return AppResponses.Success(true, message);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            return AppResponses.Failure<bool>(new("legal.conflict", "Someone else changed this document while you were editing. Reload and try again."));
        }
    }
}
