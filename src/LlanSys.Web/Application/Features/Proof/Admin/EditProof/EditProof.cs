using LlanSys.Web.Application.Features.Content.Common;
using LlanSys.Web.Application.Features.Media.Common;
using LlanSys.Web.Application.Features.Seo.Common;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Features.Proof;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using LlanSys.Web.SharedKernel.RichText;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Proof.Admin.EditProof;

public sealed class TestimonialModel
{
    public Guid? Id
    {
        get; set;
    }

    public uint Version
    {
        get; set;
    }

    public string Quote { get; set; } = string.Empty;

    public string PersonName { get; set; } = string.Empty;

    public string? PersonRole
    {
        get; set;
    }

    public string? Organisation
    {
        get; set;
    }

    public string? ProductSlug
    {
        get; set;
    }

    public Guid? LogoMediaId
    {
        get; set;
    }

    public string? LogoUrl
    {
        get; set;
    }

    public bool ConsentReceived
    {
        get; set;
    }

    public string? ConsentNote
    {
        get; set;
    }

    public string? ConsentRecordedBy
    {
        get; set;
    }

    public DateTimeOffset? ConsentRecordedAt
    {
        get; set;
    }

    public bool IsPublished
    {
        get; set;
    }

    public int DisplayOrder
    {
        get; set;
    }
}

public sealed class CaseStudyModel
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

    public string Title { get; set; } = string.Empty;

    public string Organisation { get; set; } = string.Empty;

    public string? ProductSlug
    {
        get; set;
    }

    public string Summary { get; set; } = string.Empty;

    public string? ChallengeHtml
    {
        get; set;
    }

    public string? SolutionHtml
    {
        get; set;
    }

    public string? ResultsHtml
    {
        get; set;
    }

    public List<ImageRow> Images { get; set; } = [];

    public bool ConsentReceived
    {
        get; set;
    }

    public string? ConsentNote
    {
        get; set;
    }

    public string? ConsentRecordedBy
    {
        get; set;
    }

    public DateTimeOffset? ConsentRecordedAt
    {
        get; set;
    }

    public bool IsPublished
    {
        get; set;
    }

    public sealed class ImageRow
    {
        public Guid MediaId
        {
            get; set;
        }

        public string Url { get; set; } = string.Empty;

        public string Alt { get; set; } = string.Empty;

        public string? Caption
        {
            get; set;
        }
    }
}

/// <summary>Testimonials and case studies. Nothing can be published until the customer's consent is recorded.</summary>
public sealed class EditProof(IDbContextFactory<ApplicationDBContext> contextFactory, TimeProvider clock, Redirects redirects, ContentHistory history)
{
    private const string NoConsent = "Record the customer's written consent before publishing.";

    public async Task<IReadOnlyList<TestimonialModel>> ListTestimonialsAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Testimonials.AsNoTracking().OrderBy(t => t.DisplayOrder).ThenBy(t => t.PersonName).ToListAsync(cancellationToken);
        return [.. rows.Select(t => new TestimonialModel
        {
            Id = t.Id,
            Version = t.Version,
            Quote = t.Quote,
            PersonName = t.PersonName,
            PersonRole = t.PersonRole,
            Organisation = t.Organisation,
            ProductSlug = t.ProductSlug,
            LogoMediaId = t.LogoMediaId,
            LogoUrl = t.LogoUrl,
            ConsentReceived = t.Consent.Received,
            ConsentNote = t.Consent.Note,
            ConsentRecordedBy = t.Consent.RecordedBy,
            ConsentRecordedAt = t.Consent.RecordedAt,
            IsPublished = t.IsPublished,
            DisplayOrder = t.DisplayOrder
        })];
    }

    public async Task<AppResponse<bool>> SaveTestimonialAsync(TestimonialModel model, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.Quote) || model.Quote.Length > 800 || string.IsNullOrWhiteSpace(model.PersonName) || model.PersonName.Length > 120)
        {
            return Fail("proof.invalid", "Enter the quote (up to 800 characters) and the person's name.");
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (!await ProductExistsAsync(db, model.ProductSlug, cancellationToken))
        {
            return Fail("proof.product", "Choose a product from the list.");
        }

        Testimonial item;
        if (model.Id is { } id)
        {
            var existing = await db.Testimonials.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (existing is null)
            {
                return Fail("proof.not_found", "This testimonial was deleted by someone else.");
            }

            db.Entry(existing).Property(t => t.Version).OriginalValue = model.Version;
            item = existing;
        }
        else
        {
            item = Testimonial.Create();
            db.Testimonials.Add(item);
        }

        item.Quote = model.Quote.Trim();
        item.PersonName = model.PersonName.Trim();
        item.PersonRole = Clean(model.PersonRole, 120);
        item.Organisation = Clean(model.Organisation, 150);
        item.ProductSlug = Clean(model.ProductSlug, 80);
        item.LogoMediaId = model.LogoMediaId;
        item.LogoUrl = model.LogoMediaId is null ? null : model.LogoUrl;
        item.DisplayOrder = model.DisplayOrder;
        item.Consent = Consent(item.Consent, model.ConsentReceived, model.ConsentNote, actor);
        if (!item.SetPublished(model.IsPublished))
        {
            return Fail("proof.consent", NoConsent);
        }

        if (!await MediaUploads.SyncAsync(db, MediaOwners.Testimonial, item.Id, model.LogoMediaId is { } logo ? [logo] : [], clock.GetUtcNow(), cancellationToken))
        {
            return Fail("proof.media", "The logo is no longer available. Upload it again.");
        }

        return await SaveAsync(db, cancellationToken);
    }

    public async Task<AppResponse<bool>> DeleteTestimonialAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await db.Testimonials.SingleOrDefaultAsync(t => t.Id == id, cancellationToken) is { } item)
        {
            db.Testimonials.Remove(item);
            await MediaUploads.ReleaseAllAsync(db, MediaOwners.Testimonial, id, clock.GetUtcNow(), cancellationToken);
        }

        return await SaveAsync(db, cancellationToken);
    }

    public async Task<IReadOnlyList<(Guid Id, string Title, string Organisation, bool IsPublished, bool ConsentReceived)>> ListCaseStudiesAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.CaseStudies.AsNoTracking().OrderByDescending(c => c.UpdatedAt).ToListAsync(cancellationToken);
        return [.. rows.Select(c => (c.Id, c.Title, c.Organisation, c.IsPublished, c.Consent.Received))];
    }

    public async Task<CaseStudyModel?> LoadCaseStudyAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var c = await db.CaseStudies.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return c is null ? null : new CaseStudyModel
        {
            Id = c.Id,
            Version = c.Version,
            Slug = c.Slug,
            Title = c.Title,
            Organisation = c.Organisation,
            ProductSlug = c.ProductSlug,
            Summary = c.Summary,
            ChallengeHtml = c.ChallengeHtml,
            SolutionHtml = c.SolutionHtml,
            ResultsHtml = c.ResultsHtml,
            Images = [.. c.Images.Select(i => new CaseStudyModel.ImageRow { MediaId = i.MediaId, Url = i.Url, Alt = i.Alt, Caption = i.Caption })],
            ConsentReceived = c.Consent.Received,
            ConsentNote = c.Consent.Note,
            ConsentRecordedBy = c.Consent.RecordedBy,
            ConsentRecordedAt = c.Consent.RecordedAt,
            IsPublished = c.IsPublished
        };
    }

    /// <summary>An earlier version, ready to be saved over the current one. Consent is never restored from history.</summary>
    public async Task<CaseStudyModel?> LoadCaseStudyRevisionAsync(Guid id, int number, CancellationToken cancellationToken)
    {
        var current = await LoadCaseStudyAsync(id, cancellationToken);
        var old = await history.LoadAsync<CaseStudyModel>(ContentTypes.CaseStudy, id, number, cancellationToken);
        if (current is null || old is null)
        {
            return null;
        }

        old.Id = id;
        old.Version = current.Version;
        old.ConsentReceived = current.ConsentReceived;
        old.ConsentNote = current.ConsentNote;
        old.ConsentRecordedBy = current.ConsentRecordedBy;
        old.ConsentRecordedAt = current.ConsentRecordedAt;
        old.IsPublished = old.IsPublished && current.ConsentReceived;
        return old;
    }

    public async Task<AppResponse<Guid>> SaveCaseStudyAsync(CaseStudyModel model, string actor, CancellationToken cancellationToken, string? note = null)
    {
        var problem = ValidateCaseStudy(model);
        if (problem is not null)
        {
            return AppResponses.Failure<Guid>(new("proof.invalid", problem));
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (!await ProductExistsAsync(db, model.ProductSlug, cancellationToken))
        {
            return AppResponses.Failure<Guid>(new("proof.product", "Choose a product from the list."));
        }

        if (await db.CaseStudies.AnyAsync(c => c.Slug == model.Slug && c.Id != model.Id, cancellationToken))
        {
            return AppResponses.Failure<Guid>(new("proof.slug", "Another case study already uses that address."));
        }

        CaseStudy item;
        if (model.Id is { } id)
        {
            var existing = await db.CaseStudies.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
            if (existing is null)
            {
                return AppResponses.Failure<Guid>(new("proof.not_found", "This case study was deleted by someone else."));
            }

            db.Entry(existing).Property(c => c.Version).OriginalValue = model.Version;
            item = existing;
        }
        else
        {
            item = CaseStudy.Create();
            db.CaseStudies.Add(item);
        }

        var now = clock.GetUtcNow();

        // A case study that has been public keeps its old address working (301 to the new one).
        var newSlug = model.Slug.Trim();
        var moved = item.PublishedAt is not null && item.Slug.Length > 0 && item.Slug != newSlug;
        if (moved)
        {
            await Redirects.RecordMoveAsync(db, $"/case-studies/{item.Slug}", $"/case-studies/{newSlug}", now, cancellationToken);
        }

        item.Slug = newSlug;
        item.Title = model.Title.Trim();
        item.Organisation = model.Organisation.Trim();
        item.ProductSlug = Clean(model.ProductSlug, 80);
        item.Summary = model.Summary.Trim();
        item.ChallengeHtml = NullIfEmpty(RichTextSanitizer.Sanitize(model.ChallengeHtml));
        item.SolutionHtml = NullIfEmpty(RichTextSanitizer.Sanitize(model.SolutionHtml));
        item.ResultsHtml = NullIfEmpty(RichTextSanitizer.Sanitize(model.ResultsHtml));
        item.Images = [.. model.Images.Select(i => new CaseStudyImage(i.MediaId, i.Url, i.Alt.Trim(), Clean(i.Caption, 200)))];
        item.Consent = Consent(item.Consent, model.ConsentReceived, model.ConsentNote, actor);
        item.UpdatedAt = now;
        if (!item.SetPublished(model.IsPublished, now))
        {
            return AppResponses.Failure<Guid>(new("proof.consent", NoConsent));
        }

        if (!await MediaUploads.SyncAsync(db, MediaOwners.CaseStudy, item.Id, [.. model.Images.Select(i => i.MediaId)], now, cancellationToken))
        {
            return AppResponses.Failure<Guid>(new("proof.media", "One of the images is no longer available. Upload it again."));
        }

        var saved = await SaveAsync(db, cancellationToken);
        if (saved.IsSuccess && moved)
        {
            redirects.Invalidate();
        }

        if (saved.IsSuccess && await LoadCaseStudyAsync(item.Id, cancellationToken) is { } snapshot)
        {
            await history.RecordAsync(ContentTypes.CaseStudy, item.Id, snapshot, snapshot.Title, note ?? (item.IsPublished ? "Published" : "Draft"), actor, cancellationToken);
        }

        return saved.IsSuccess ? AppResponses.Success(item.Id, "Saved.") : AppResponses.Failure<Guid>(saved.Error!);
    }

    public async Task<AppResponse<bool>> DeleteCaseStudyAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await db.CaseStudies.SingleOrDefaultAsync(c => c.Id == id, cancellationToken) is { } item)
        {
            db.CaseStudies.Remove(item);
            await MediaUploads.ReleaseAllAsync(db, MediaOwners.CaseStudy, id, clock.GetUtcNow(), cancellationToken);
            await ContentHistory.DeleteAllAsync(db, ContentTypes.CaseStudy, id, cancellationToken);
        }

        return await SaveAsync(db, cancellationToken);
    }

    private static string? ValidateCaseStudy(CaseStudyModel m)
    {
        if (!ProductRules.IsValidSlug(m.Slug))
        {
            return "Use lowercase letters, digits and hyphens for the address, e.g. sunrise-academy-marking.";
        }

        if (string.IsNullOrWhiteSpace(m.Title) || m.Title.Length > 160 || string.IsNullOrWhiteSpace(m.Organisation) || m.Organisation.Length > 150)
        {
            return "Enter a title (up to 160 characters) and the organisation.";
        }

        if (string.IsNullOrWhiteSpace(m.Summary) || m.Summary.Length > 600)
        {
            return "Write a short summary (up to 600 characters).";
        }

        if (m.Images.Count > CaseStudy.MaxImages || m.Images.Any(i => string.IsNullOrWhiteSpace(i.Alt)))
        {
            return $"Use up to {CaseStudy.MaxImages} images, each with a description (alt text).";
        }

        return new[] { m.ChallengeHtml, m.SolutionHtml, m.ResultsHtml }.Any(h => (h?.Length ?? 0) > RichTextSanitizer.MaxLength)
            ? "One of the sections is too long."
            : null;
    }

    /// <summary>Keeps who recorded consent and when; ticking it again does not overwrite the original record.</summary>
    private ConsentRecord Consent(ConsentRecord current, bool received, string? note, string actor)
    {
        if (!received)
        {
            return ConsentRecord.None;
        }

        return current.Received
            ? current with
            {
                Note = Clean(note, 500)
            }
            : new ConsentRecord(true, Clean(note, 500), actor, clock.GetUtcNow());
    }

    private static async Task<bool> ProductExistsAsync(ApplicationDBContext db, string? slug, CancellationToken cancellationToken)
    {
        return string.IsNullOrWhiteSpace(slug) || await db.Products.AnyAsync(p => p.Slug == slug, cancellationToken);
    }

    private static async Task<AppResponse<bool>> SaveAsync(ApplicationDBContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return AppResponses.Success(true, "Saved.");
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail("content.conflict", "Someone else saved this while you were editing. Reload to see their changes.");
        }
    }

    private static string? NullIfEmpty(string value)
    {
        return value.Length == 0 ? null : value;
    }

    private static string? Clean(string? value, int max)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > max ? trimmed[..max] : trimmed;
    }

    private static AppResponse<bool> Fail(string code, string message)
    {
        return AppResponses.Failure<bool>(new(code, message));
    }
}
