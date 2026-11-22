using LlanSys.Web.Application.Features.Content.Common;
using LlanSys.Web.Application.Features.Media.Common;
using LlanSys.Web.Application.Features.Seo.Common;
using LlanSys.Web.Domain.Features.Blog;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using LlanSys.Web.SharedKernel.RichText;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Blog.Admin.EditBlog;

public sealed class BlogPostModel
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

    public string Summary { get; set; } = string.Empty;

    public string? BodyHtml
    {
        get; set;
    }

    public string AuthorName { get; set; } = string.Empty;

    /// <summary>Comma-separated in the editor.</summary>
    public string Tags { get; set; } = string.Empty;

    public string? ProductSlug
    {
        get; set;
    }

    public List<ContentImageRow> Images { get; set; } = [];

    public bool IsPublished
    {
        get; set;
    }

    public DateTimeOffset? PublishedAt
    {
        get; set;
    }
}

public sealed record BlogPostRow(Guid Id, string Title, string Slug, bool IsPublished, DateTimeOffset? PublishedAt, DateTimeOffset UpdatedAt);

/// <summary>Writes, publishes and deletes blog posts. Every save is kept in the edit history.</summary>
public sealed class EditBlog(IDbContextFactory<ApplicationDBContext> contextFactory, TimeProvider clock, Redirects redirects, ContentHistory history)
{
    public async Task<IReadOnlyList<BlogPostRow>> ListAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.BlogPosts.AsNoTracking().OrderByDescending(p => p.UpdatedAt)
            .Select(p => new BlogPostRow(p.Id, p.Title, p.Slug, p.IsPublished, p.PublishedAt, p.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<BlogPostModel?> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var p = await db.BlogPosts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return p is null ? null : new BlogPostModel
        {
            Id = p.Id,
            Version = p.Version,
            Slug = p.Slug,
            Title = p.Title,
            Summary = p.Summary,
            BodyHtml = p.BodyHtml,
            AuthorName = p.AuthorName,
            Tags = string.Join(", ", p.Tags),
            ProductSlug = p.ProductSlug,
            Images = [.. p.Images.Select(i => new ContentImageRow { MediaId = i.MediaId, Url = i.Url, Alt = i.Alt, Caption = i.Caption })],
            IsPublished = p.IsPublished,
            PublishedAt = p.PublishedAt
        };
    }

    /// <summary>An earlier version, ready to be saved over the current one (keeps the current concurrency version).</summary>
    public async Task<BlogPostModel?> LoadRevisionAsync(Guid id, int number, CancellationToken cancellationToken)
    {
        var current = await LoadAsync(id, cancellationToken);
        var old = await history.LoadAsync<BlogPostModel>(ContentTypes.BlogPost, id, number, cancellationToken);
        if (current is null || old is null)
        {
            return null;
        }

        old.Id = id;
        old.Version = current.Version;
        old.PublishedAt = current.PublishedAt;
        return old;
    }

    public async Task<AppResponse<Guid>> SaveAsync(BlogPostModel model, string actor, string? note, CancellationToken cancellationToken)
    {
        var problem = Validate(model);
        if (problem is not null)
        {
            return Fail("blog.invalid", problem);
        }

        var tags = ParseTags(model.Tags);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(model.ProductSlug) && !await db.Products.AnyAsync(p => p.Slug == model.ProductSlug, cancellationToken))
        {
            return Fail("blog.product", "Choose a product from the list.");
        }

        var slug = model.Slug.Trim();
        if (await db.BlogPosts.AnyAsync(p => p.Slug == slug && p.Id != model.Id, cancellationToken))
        {
            return Fail("blog.slug", "Another post already uses that address.");
        }

        BlogPost post;
        if (model.Id is { } id)
        {
            var existing = await db.BlogPosts.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (existing is null)
            {
                return Fail("blog.not_found", "This post was deleted by someone else.");
            }

            db.Entry(existing).Property(p => p.Version).OriginalValue = model.Version;
            post = existing;
        }
        else
        {
            post = BlogPost.Create();
            db.BlogPosts.Add(post);
        }

        var now = clock.GetUtcNow();

        // A post that has been public keeps its old address working (301 to the new one).
        var moved = post.PublishedAt is not null && post.Slug.Length > 0 && post.Slug != slug;
        if (moved)
        {
            await Redirects.RecordMoveAsync(db, $"/blog/{post.Slug}", $"/blog/{slug}", now, cancellationToken);
        }

        post.Slug = slug;
        post.Title = model.Title.Trim();
        post.Summary = model.Summary.Trim();
        post.BodyHtml = RichTextSanitizer.Sanitize(model.BodyHtml);
        post.AuthorName = model.AuthorName.Trim();
        post.Tags = tags;
        post.ProductSlug = string.IsNullOrWhiteSpace(model.ProductSlug) ? null : model.ProductSlug.Trim();
        post.Images = [.. model.Images.Select(i => new ContentImage(i.MediaId, i.Url, i.Alt.Trim(), string.IsNullOrWhiteSpace(i.Caption) ? null : i.Caption.Trim()))];
        post.SetPublished(model.IsPublished, now);
        post.UpdatedAt = now;

        if (!await MediaUploads.SyncAsync(db, MediaOwners.BlogPost, post.Id, [.. model.Images.Select(i => i.MediaId)], now, cancellationToken))
        {
            return Fail("blog.media", "One of the images is no longer available. Upload it again.");
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail("content.conflict", "Someone else saved this post while you were editing. Reload to see their changes.");
        }

        if (moved)
        {
            redirects.Invalidate();
        }

        var saved = await LoadAsync(post.Id, cancellationToken);
        await history.RecordAsync(ContentTypes.BlogPost, post.Id, saved!, saved!.Title, note ?? (post.IsPublished ? "Published" : "Draft"), actor, cancellationToken);
        return AppResponses.Success(post.Id, post.IsPublished ? "Saved and published." : "Saved as a draft.");
    }

    public async Task<AppResponse<bool>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await db.BlogPosts.SingleOrDefaultAsync(p => p.Id == id, cancellationToken) is { } post)
        {
            db.BlogPosts.Remove(post);
            await MediaUploads.ReleaseAllAsync(db, MediaOwners.BlogPost, id, clock.GetUtcNow(), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await ContentHistory.DeleteAllAsync(db, ContentTypes.BlogPost, id, cancellationToken);
        }

        return AppResponses.Success(true, "Deleted.");
    }

    public static List<string> ParseTags(string? text)
    {
        return [.. (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(BlogPost.NormaliseTag)
            .Where(t => t.Length is > 0 and <= 40)
            .Distinct(StringComparer.Ordinal)];
    }

    private static string? Validate(BlogPostModel m)
    {
        if (!ProductRules.IsValidSlug(m.Slug))
        {
            return "Use lowercase letters, digits and hyphens for the address, e.g. mpesa-school-fees.";
        }

        if (string.IsNullOrWhiteSpace(m.Title) || m.Title.Length > 160)
        {
            return "Enter a title (up to 160 characters).";
        }

        if (string.IsNullOrWhiteSpace(m.Summary) || m.Summary.Length > 300)
        {
            return "Write a short summary (up to 300 characters); it is shown in search results.";
        }

        if (string.IsNullOrWhiteSpace(m.AuthorName) || m.AuthorName.Length > 120)
        {
            return "Enter the author's name.";
        }

        if (m.IsPublished && string.IsNullOrWhiteSpace(RichTextSanitizer.Sanitize(m.BodyHtml)))
        {
            return "Write the article before publishing it.";
        }

        if ((m.BodyHtml?.Length ?? 0) > RichTextSanitizer.MaxLength)
        {
            return "The article is too long.";
        }

        if (ParseTags(m.Tags).Count > BlogPost.MaxTags)
        {
            return $"Use up to {BlogPost.MaxTags} tags.";
        }

        return m.Images.Count > BlogPost.MaxImages || m.Images.Any(i => string.IsNullOrWhiteSpace(i.Alt))
            ? $"Use up to {BlogPost.MaxImages} images, each with a description (alt text)."
            : null;
    }

    private static AppResponse<Guid> Fail(string code, string message)
    {
        return AppResponses.Failure<Guid>(new(code, message));
    }
}
