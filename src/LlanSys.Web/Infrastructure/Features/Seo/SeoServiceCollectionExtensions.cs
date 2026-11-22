using System.Security.Cryptography;
using System.Text;
using LlanSys.Web.Application.Features.Seo.Common;
using LlanSys.Web.Domain.Shared;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LlanSys.Web.Infrastructure.Features.Seo;

public static class SeoServiceCollectionExtensions
{
    public static IServiceCollection AddSeo(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddSingleton<ShareImageRenderer>();
        services.AddSingleton<Redirects>();
        return services;
    }

    /// <summary>
    /// Social share images. Only known pages get one (the site, published products and case studies): text never
    /// comes from the URL, so nobody can generate images carrying their own words on this domain.
    /// Rendered once per content version and cached.
    /// </summary>
    public static void MapShareImageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/og/site.png",
            (ShareImageRenderer renderer, IMemoryCache cache, IConfiguration configuration) =>
                Png(cache, "og:site", () => renderer.Render("Software that takes the paperwork off your hands", "Exam marking, payments, POS, Sacco, insurance, hospital and pharmacy systems for Kenyan organisations.", "#2563eb", Host(configuration))));

        endpoints.MapGet(
            "/og/logo.png",
            (ShareImageRenderer renderer, IMemoryCache cache) =>
                Png(cache, "og:logo", renderer.RenderLogo));

        endpoints.MapGet(
            "/og/product/{slug}.png",
            async (string slug, ShareImageRenderer renderer, IMemoryCache cache, IConfiguration configuration, IDbContextFactory<ApplicationDBContext> contexts, CancellationToken cancellationToken) =>
            {
                await using var db = await contexts.CreateDbContextAsync(cancellationToken);
                var p = await db.Products.AsNoTracking().Where(x => x.Slug == slug && x.Publication == PublicationStatus.Published)
                    .Select(x => new { x.Name, x.Tagline, x.AccentColor })
                    .SingleOrDefaultAsync(cancellationToken);
                return p is null
                    ? (IResult)Results.NotFound()
                    : Png(cache, Key("product", p.Name, p.Tagline, p.AccentColor), () => renderer.Render(p.Name, p.Tagline, p.AccentColor, Host(configuration)));
            });

        endpoints.MapGet(
            "/og/case-study/{slug}.png",
            async (string slug, ShareImageRenderer renderer, IMemoryCache cache, IConfiguration configuration, IDbContextFactory<ApplicationDBContext> contexts, CancellationToken cancellationToken) =>
            {
                await using var db = await contexts.CreateDbContextAsync(cancellationToken);
                var c = await db.CaseStudies.AsNoTracking().Where(x => x.Slug == slug && x.IsPublished)
                    .Select(x => new { x.Title, x.Organisation })
                    .SingleOrDefaultAsync(cancellationToken);
                return c is null
                    ? (IResult)Results.NotFound()
                    : Png(cache, Key("case", c.Title, c.Organisation), () => renderer.Render(c.Title, $"Case study · {c.Organisation}", "#0d9488", Host(configuration)));
            });

        endpoints.MapGet(
            "/og/blog/{slug}.png",
            async (string slug, ShareImageRenderer renderer, IMemoryCache cache, IConfiguration configuration, IDbContextFactory<ApplicationDBContext> contexts, CancellationToken cancellationToken) =>
            {
                await using var db = await contexts.CreateDbContextAsync(cancellationToken);
                var p = await db.BlogPosts.AsNoTracking().Where(x => x.Slug == slug && x.IsPublished)
                    .Select(x => new { x.Title, x.Summary })
                    .SingleOrDefaultAsync(cancellationToken);
                return p is null
                    ? (IResult)Results.NotFound()
                    : Png(cache, Key("blog", p.Title, p.Summary), () => renderer.Render(p.Title, p.Summary, "#7c3aed", Host(configuration)));
            });

        endpoints.MapGet(
            "/og/industry/{slug}.png",
            async (string slug, ShareImageRenderer renderer, IMemoryCache cache, IConfiguration configuration, IDbContextFactory<ApplicationDBContext> contexts, CancellationToken cancellationToken) =>
            {
                await using var db = await contexts.CreateDbContextAsync(cancellationToken);
                var i = await db.Industries.AsNoTracking().Where(x => x.Slug == slug && x.IsPublished)
                    .Select(x => new { x.Name, x.Summary })
                    .SingleOrDefaultAsync(cancellationToken);
                return i is null
                    ? (IResult)Results.NotFound()
                    : Png(cache, Key("industry", i.Name, i.Summary), () => renderer.Render($"LlanSys for {i.Name.ToLowerInvariant()}", i.Summary, "#ea580c", Host(configuration)));
            });
    }

    /// <summary>The public domain shown on share images, from PublicSite:PublicOrigin (e.g. www.example.co.ke).</summary>
    private static string Host(IConfiguration configuration)
    {
        return Uri.TryCreate(configuration["PublicSite:PublicOrigin"], UriKind.Absolute, out var origin) ? origin.Host : "LlanSys";
    }

    private static CacheControlResult Png(IMemoryCache cache, string key, Func<byte[]> render)
    {
        var bytes = cache.GetOrCreate(
            key,
            entry =>
            {
                entry.SlidingExpiration = TimeSpan.FromHours(12);
                entry.Size = null;
                return render();
            })!;
        return Results.Bytes(bytes, "image/png", lastModified: null, entityTag: null)
            .WithCacheControl("public, max-age=86400");
    }

    /// <summary>The cache key changes whenever the text changes, so edits show up without manual purging.</summary>
    private static string Key(params string[] parts)
    {
        return "og:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', parts))))[..24];
    }

    private static CacheControlResult WithCacheControl(this IResult result, string value)
    {
        return new CacheControlResult(result, value);
    }

    private sealed class CacheControlResult(IResult inner, string value) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.CacheControl = value;
            return inner.ExecuteAsync(httpContext);
        }
    }
}
