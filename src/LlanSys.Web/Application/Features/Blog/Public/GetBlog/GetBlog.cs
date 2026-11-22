using LlanSys.Web.Application.Features.Content.Common;
using LlanSys.Web.Domain.Features.Blog;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Blog.Public.GetBlog;

public sealed record BlogCard(string Slug, string Title, string Summary, string AuthorName, DateTimeOffset PublishedAt, IReadOnlyList<string> Tags, string? CoverUrl, string? CoverAlt);

public sealed record BlogPage(IReadOnlyList<BlogCard> Posts, int Page, int PageCount, IReadOnlyList<string> AllTags);

/// <summary>Published posts only, unless the request carries a valid preview link for that post.</summary>
public sealed class GetBlog(IDbContextFactory<ApplicationDBContext> contextFactory, PreviewLinks previews)
{
    public const int PageSize = 12;

    public async Task<BlogPage> ListAsync(string? tag, int page, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var published = db.BlogPosts.AsNoTracking().Where(p => p.IsPublished);

        var allTags = (await published.Select(p => p.Tags).ToListAsync(cancellationToken))
            .SelectMany(t => t)
            .GroupBy(t => t, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key)
            .Take(30)
            .ToList();

        var query = published;
        if (!string.IsNullOrWhiteSpace(tag))
        {
            var normalised = BlogPost.NormaliseTag(tag);
            query = query.Where(p => p.Tags.Contains(normalised));
        }

        var total = await query.CountAsync(cancellationToken);
        var pageCount = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, pageCount);

        var rows = await query.OrderByDescending(p => p.PublishedAt).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
        return new BlogPage([.. rows.Select(ToCard)], page, pageCount, allTags);
    }

    /// <summary>The post and whether it is being shown through a preview link; null when it may not be shown.</summary>
    public async Task<(BlogPost Post, bool IsPreview)?> PostAsync(string slug, string? previewToken, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var post = await db.BlogPosts.AsNoTracking().SingleOrDefaultAsync(p => p.Slug == slug, cancellationToken);
        if (post is null)
        {
            return null;
        }

        var preview = previews.IsValid(previewToken, ContentTypes.BlogPost, post.Id);
        return post.IsPublished || preview ? (post, preview) : null;
    }

    /// <summary>Up to three other published posts sharing a tag or product with this one.</summary>
    public async Task<IReadOnlyList<BlogCard>> RelatedAsync(BlogPost post, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var candidates = await db.BlogPosts.AsNoTracking().Where(p => p.IsPublished && p.Id != post.Id)
            .OrderByDescending(p => p.PublishedAt)
            .Take(50)
            .ToListAsync(cancellationToken);
        return [.. candidates
            .Select(p => (Post: p, Score: p.Tags.Intersect(post.Tags).Count() + (post.ProductSlug is not null && p.ProductSlug == post.ProductSlug ? 2 : 0)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(3)
            .Select(x => ToCard(x.Post))];
    }

    public async Task<IReadOnlyList<BlogCard>> LatestAsync(int count, string? productSlug, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var query = db.BlogPosts.AsNoTracking().Where(p => p.IsPublished);
        if (productSlug is not null)
        {
            query = query.Where(p => p.ProductSlug == productSlug);
        }

        var rows = await query.OrderByDescending(p => p.PublishedAt).Take(count).ToListAsync(cancellationToken);
        return [.. rows.Select(ToCard)];
    }

    private static BlogCard ToCard(BlogPost p)
    {
        var cover = p.Images.FirstOrDefault();
        return new BlogCard(p.Slug, p.Title, p.Summary, p.AuthorName, p.PublishedAt ?? p.UpdatedAt, p.Tags, cover?.Url, cover?.Alt);
    }
}
