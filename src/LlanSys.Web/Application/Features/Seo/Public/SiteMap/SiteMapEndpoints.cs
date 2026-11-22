using System.Globalization;
using System.Text;
using System.Xml;
using LlanSys.Web.Domain.Shared;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Seo.Public.SiteMap;

/// <summary>
/// /robots.txt and /sitemap.xml, built from what is actually published: drafts, unpublished legal pages,
/// staff pages and form-only pages are never listed.
/// </summary>
public static class SiteMapEndpoints
{
    private static readonly string[] StaticPaths = ["/", "/products", "/about", "/contact", "/book-demo", "/support", "/partners"];

    public static void MapSeoEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/robots.txt",
            (IConfiguration configuration) =>
            {
                var origin = Origin(configuration);
                var body = new StringBuilder()
                    .AppendLine("User-agent: *")
                    .AppendLine("Disallow: /admin")
                    .AppendLine("Disallow: /account")
                    .AppendLine("Disallow: /trial/")
                    .AppendLine("Disallow: /privacy-request")
                    .AppendLine("Disallow: /newsletter")
                    .AppendLine()
                    .Append(CultureInfo.InvariantCulture, $"Sitemap: {origin}/sitemap.xml")
                    .AppendLine()
                    .ToString();
                return Results.Text(body, "text/plain; charset=utf-8");
            })
            .CacheOutputHeaders(TimeSpan.FromHours(1));

        endpoints.MapGet(
            "/sitemap.xml",
            async (IConfiguration configuration, IDbContextFactory<ApplicationDBContext> contexts, CancellationToken cancellationToken) =>
            {
                var origin = Origin(configuration);
                await using var db = await contexts.CreateDbContextAsync(cancellationToken);

                var products = await db.Products.AsNoTracking().Where(p => p.Publication == PublicationStatus.Published)
                    .OrderBy(p => p.DisplayOrder)
                    .Select(p => new { p.Slug, p.UpdatedAt })
                    .ToListAsync(cancellationToken);
                var studies = await db.CaseStudies.AsNoTracking().Where(c => c.IsPublished)
                    .Select(c => new { c.Slug, c.UpdatedAt })
                    .ToListAsync(cancellationToken);
                var posts = await db.BlogPosts.AsNoTracking().Where(p => p.IsPublished)
                    .OrderByDescending(p => p.PublishedAt)
                    .Select(p => new { p.Slug, p.UpdatedAt })
                    .ToListAsync(cancellationToken);
                var industries = await db.Industries.AsNoTracking().Where(i => i.IsPublished)
                    .OrderBy(i => i.DisplayOrder)
                    .Select(i => new { i.Slug, i.UpdatedAt })
                    .ToListAsync(cancellationToken);
                var legal = await db.LegalDocuments.AsNoTracking()
                    .Select(d => new { d.Kind, Latest = d.Revisions.Max(r => (DateTimeOffset?)r.PublishedAt) })
                    .Where(d => d.Latest != null)
                    .ToListAsync(cancellationToken);

                var latestContent = products.Select(p => p.UpdatedAt).DefaultIfEmpty(DateTimeOffset.UtcNow).Max();

                var urls = new List<(string Path, DateTimeOffset? LastModified)>();
                urls.AddRange(StaticPaths.Select(p => (p, (DateTimeOffset?)(p is "/" or "/products" ? latestContent : null))));
                urls.AddRange(products.Select(p => ($"/products/{p.Slug}", (DateTimeOffset?)p.UpdatedAt)));
                if (studies.Count > 0)
                {
                    urls.Add(("/case-studies", studies.Max(s => s.UpdatedAt)));
                    urls.AddRange(studies.Select(s => ($"/case-studies/{s.Slug}", (DateTimeOffset?)s.UpdatedAt)));
                }

                if (industries.Count > 0)
                {
                    urls.Add(("/industries", industries.Max(i => i.UpdatedAt)));
                    urls.AddRange(industries.Select(i => ($"/industries/{i.Slug}", (DateTimeOffset?)i.UpdatedAt)));
                }

                if (posts.Count > 0)
                {
                    urls.Add(("/blog", posts.Max(p => p.UpdatedAt)));
                    urls.AddRange(posts.Select(p => ($"/blog/{p.Slug}", (DateTimeOffset?)p.UpdatedAt)));
                }

                urls.AddRange(legal.Select(d => ($"/{Domain.Features.Legal.LegalDocument.Slug(d.Kind)}", d.Latest)));

                using var buffer = new MemoryStream();
                using (var xml = XmlWriter.Create(buffer, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
                {
                    xml.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");
                    foreach (var (path, modified) in urls)
                    {
                        xml.WriteStartElement("url");
                        xml.WriteElementString("loc", origin + (path == "/" ? "/" : path));
                        if (modified is { } lastmod)
                        {
                            xml.WriteElementString("lastmod", lastmod.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                        }

                        xml.WriteEndElement();
                    }

                    xml.WriteEndElement();
                }

                return Results.Bytes(buffer.ToArray(), "application/xml; charset=utf-8");
            })
            .CacheOutputHeaders(TimeSpan.FromMinutes(30));
    }

    private static string Origin(IConfiguration configuration)
    {
        return (configuration["PublicSite:PublicOrigin"] ?? string.Empty).TrimEnd('/');
    }

    private static RouteHandlerBuilder CacheOutputHeaders(this RouteHandlerBuilder builder, TimeSpan maxAge)
    {
        return builder.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = $"public, max-age={(int)maxAge.TotalSeconds}";
            return await next(context);
        });
    }
}
