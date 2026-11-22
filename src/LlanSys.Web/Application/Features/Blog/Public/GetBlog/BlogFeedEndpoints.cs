using System.Globalization;
using System.Text;
using System.Xml;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Blog.Public.GetBlog;

/// <summary>/blog/feed.xml: RSS 2.0 with the 20 latest published posts (summaries, not full articles).</summary>
public static class BlogFeedEndpoints
{
    public static void MapBlogFeed(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/blog/feed.xml",
            async (HttpContext http, IConfiguration configuration, IDbContextFactory<ApplicationDBContext> contexts, CancellationToken cancellationToken) =>
            {
                var origin = (configuration["PublicSite:PublicOrigin"] ?? string.Empty).TrimEnd('/');
                await using var db = await contexts.CreateDbContextAsync(cancellationToken);
                var posts = await db.BlogPosts.AsNoTracking().Where(p => p.IsPublished)
                    .OrderByDescending(p => p.PublishedAt)
                    .Take(20)
                    .Select(p => new { p.Slug, p.Title, p.Summary, p.AuthorName, p.PublishedAt, p.Tags })
                    .ToListAsync(cancellationToken);

                using var buffer = new MemoryStream();
                using (var xml = XmlWriter.Create(buffer, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
                {
                    xml.WriteStartElement("rss");
                    xml.WriteAttributeString("version", "2.0");
                    xml.WriteAttributeString("xmlns", "atom", null, "http://www.w3.org/2005/Atom");
                    xml.WriteStartElement("channel");
                    xml.WriteElementString("title", "LlanSys blog");
                    xml.WriteElementString("link", $"{origin}/blog");
                    xml.WriteElementString("description", "Guides and news from LlanSys.");
                    xml.WriteElementString("language", "en-ke");
                    xml.WriteStartElement("atom", "link", "http://www.w3.org/2005/Atom");
                    xml.WriteAttributeString("href", $"{origin}/blog/feed.xml");
                    xml.WriteAttributeString("rel", "self");
                    xml.WriteAttributeString("type", "application/rss+xml");
                    xml.WriteEndElement();
                    if (posts.Count > 0)
                    {
                        xml.WriteElementString("lastBuildDate", Rfc822(posts[0].PublishedAt));
                    }

                    foreach (var p in posts)
                    {
                        xml.WriteStartElement("item");
                        xml.WriteElementString("title", p.Title);
                        xml.WriteElementString("link", $"{origin}/blog/{p.Slug}");
                        xml.WriteStartElement("guid");
                        xml.WriteAttributeString("isPermaLink", "true");
                        xml.WriteString($"{origin}/blog/{p.Slug}");
                        xml.WriteEndElement();
                        xml.WriteElementString("description", p.Summary);
                        xml.WriteElementString("pubDate", Rfc822(p.PublishedAt));
                        foreach (var tag in p.Tags)
                        {
                            xml.WriteElementString("category", tag);
                        }

                        xml.WriteEndElement();
                    }

                    xml.WriteEndElement();
                    xml.WriteEndElement();
                }

                http.Response.Headers.CacheControl = "public, max-age=1800";
                return Results.Bytes(buffer.ToArray(), "application/rss+xml; charset=utf-8");
            });
    }

    private static string Rfc822(DateTimeOffset? value)
    {
        return (value ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("r", CultureInfo.InvariantCulture);
    }
}
