using LlanSys.Web.Application.Features.Content.Common;
using LlanSys.Web.Application.Features.Media.Common;
using LlanSys.Web.Application.Features.Seo.Common;
using LlanSys.Web.Domain.Features.Blog;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Domain.Features.Industries;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using LlanSys.Web.SharedKernel.RichText;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Industries.Admin.EditIndustries;

public sealed class IndustryModel
{
    public Guid? Id
    {
        get; set;
    }

    public uint Version
    {
        get; set;
    }

    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public string? ChallengesHtml
    {
        get; set;
    }

    public string? HowWeHelpHtml
    {
        get; set;
    }

    public List<string> ProductSlugs { get; set; } = [];

    public List<ContentImageRow> Images { get; set; } = [];

    public int DisplayOrder
    {
        get; set;
    }

    public bool IsPublished
    {
        get; set;
    }
}

public sealed record IndustryRow(Guid Id, string Name, string Slug, int DisplayOrder, bool IsPublished, int ProductCount);

/// <summary>Sector pages (schools, Saccos, clinics…). Every save is kept in the edit history.</summary>
public sealed class EditIndustries(IDbContextFactory<ApplicationDBContext> contextFactory, TimeProvider clock, Redirects redirects, ContentHistory history)
{
    public async Task<IReadOnlyList<IndustryRow>> ListAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Industries.AsNoTracking().OrderBy(i => i.DisplayOrder).ThenBy(i => i.Name).ToListAsync(cancellationToken);
        return [.. rows.Select(i => new IndustryRow(i.Id, i.Name, i.Slug, i.DisplayOrder, i.IsPublished, i.ProductSlugs.Count))];
    }

    public async Task<IndustryModel?> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var i = await db.Industries.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return i is null ? null : new IndustryModel
        {
            Id = i.Id,
            Version = i.Version,
            Slug = i.Slug,
            Name = i.Name,
            Summary = i.Summary,
            ChallengesHtml = i.ChallengesHtml,
            HowWeHelpHtml = i.HowWeHelpHtml,
            ProductSlugs = [.. i.ProductSlugs],
            Images = [.. i.Images.Select(x => new ContentImageRow { MediaId = x.MediaId, Url = x.Url, Alt = x.Alt, Caption = x.Caption })],
            DisplayOrder = i.DisplayOrder,
            IsPublished = i.IsPublished
        };
    }

    public async Task<IndustryModel?> LoadRevisionAsync(Guid id, int number, CancellationToken cancellationToken)
    {
        var current = await LoadAsync(id, cancellationToken);
        var old = await history.LoadAsync<IndustryModel>(ContentTypes.Industry, id, number, cancellationToken);
        if (current is null || old is null)
        {
            return null;
        }

        old.Id = id;
        old.Version = current.Version;
        return old;
    }

    public async Task<AppResponse<Guid>> SaveAsync(IndustryModel model, string actor, string? note, CancellationToken cancellationToken)
    {
        var problem = Validate(model);
        if (problem is not null)
        {
            return Fail("industry.invalid", problem);
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var known = await db.Products.Select(p => p.Slug).ToListAsync(cancellationToken);
        if (model.ProductSlugs.Any(s => !known.Contains(s)))
        {
            return Fail("industry.product", "Choose products from the list.");
        }

        var slug = model.Slug.Trim();
        if (await db.Industries.AnyAsync(i => i.Slug == slug && i.Id != model.Id, cancellationToken))
        {
            return Fail("industry.slug", "Another industry already uses that address.");
        }

        Industry item;
        if (model.Id is { } id)
        {
            var existing = await db.Industries.SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
            if (existing is null)
            {
                return Fail("industry.not_found", "This industry was deleted by someone else.");
            }

            db.Entry(existing).Property(i => i.Version).OriginalValue = model.Version;
            item = existing;
        }
        else
        {
            item = Industry.Create();
            db.Industries.Add(item);
        }

        var now = clock.GetUtcNow();
        var moved = item.PublishedAt is not null && item.Slug.Length > 0 && item.Slug != slug;
        if (moved)
        {
            await Redirects.RecordMoveAsync(db, $"/industries/{item.Slug}", $"/industries/{slug}", now, cancellationToken);
        }

        item.Slug = slug;
        item.Name = model.Name.Trim();
        item.Summary = model.Summary.Trim();
        item.ChallengesHtml = NullIfEmpty(RichTextSanitizer.Sanitize(model.ChallengesHtml));
        item.HowWeHelpHtml = NullIfEmpty(RichTextSanitizer.Sanitize(model.HowWeHelpHtml));
        item.ProductSlugs = [.. model.ProductSlugs.Distinct(StringComparer.Ordinal)];
        item.Images = [.. model.Images.Select(i => new ContentImage(i.MediaId, i.Url, i.Alt.Trim(), string.IsNullOrWhiteSpace(i.Caption) ? null : i.Caption.Trim()))];
        item.DisplayOrder = model.DisplayOrder;
        item.SetPublished(model.IsPublished, now);
        item.UpdatedAt = now;

        if (!await MediaUploads.SyncAsync(db, MediaOwners.Industry, item.Id, [.. model.Images.Select(i => i.MediaId)], now, cancellationToken))
        {
            return Fail("industry.media", "One of the images is no longer available. Upload it again.");
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail("content.conflict", "Someone else saved this industry while you were editing. Reload to see their changes.");
        }

        if (moved)
        {
            redirects.Invalidate();
        }

        var saved = await LoadAsync(item.Id, cancellationToken);
        await history.RecordAsync(ContentTypes.Industry, item.Id, saved!, saved!.Name, note ?? (item.IsPublished ? "Published" : "Draft"), actor, cancellationToken);
        return AppResponses.Success(item.Id, item.IsPublished ? "Saved and published." : "Saved as a draft.");
    }

    public async Task<AppResponse<bool>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await db.Industries.SingleOrDefaultAsync(i => i.Id == id, cancellationToken) is { } item)
        {
            db.Industries.Remove(item);
            await MediaUploads.ReleaseAllAsync(db, MediaOwners.Industry, id, clock.GetUtcNow(), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await ContentHistory.DeleteAllAsync(db, ContentTypes.Industry, id, cancellationToken);
        }

        return AppResponses.Success(true, "Deleted.");
    }

    private static string? Validate(IndustryModel m)
    {
        if (!ProductRules.IsValidSlug(m.Slug))
        {
            return "Use lowercase letters, digits and hyphens for the address, e.g. schools.";
        }

        if (string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 80)
        {
            return "Enter the industry name (up to 80 characters).";
        }

        if (string.IsNullOrWhiteSpace(m.Summary) || m.Summary.Length > 300)
        {
            return "Write a short summary (up to 300 characters).";
        }

        if (m.IsPublished && m.ProductSlugs.Count == 0)
        {
            return "Choose at least one product before publishing.";
        }

        if (new[] { m.ChallengesHtml, m.HowWeHelpHtml }.Any(h => (h?.Length ?? 0) > RichTextSanitizer.MaxLength))
        {
            return "One of the sections is too long.";
        }

        return m.Images.Count > Industry.MaxImages || m.Images.Any(i => string.IsNullOrWhiteSpace(i.Alt))
            ? $"Use up to {Industry.MaxImages} images, each with a description (alt text)."
            : null;
    }

    private static string? NullIfEmpty(string value)
    {
        return value.Length == 0 ? null : value;
    }

    private static AppResponse<Guid> Fail(string code, string message)
    {
        return AppResponses.Failure<Guid>(new(code, message));
    }
}
