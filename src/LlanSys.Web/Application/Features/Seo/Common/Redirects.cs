using LlanSys.Web.Domain.Features.Seo;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LlanSys.Web.Application.Features.Seo.Common;

/// <summary>Records and serves 301 redirects for pages whose address changed.</summary>
public sealed class Redirects(IDbContextFactory<ApplicationDBContext> contextFactory, IMemoryCache cache)
{
    private const string CacheKey = "seo:redirects";

    /// <summary>
    /// Inside an owner's save: point <paramref name="oldPath"/> at <paramref name="newPath"/>, re-point older
    /// redirects so there are never chains, and drop any redirect away from the new address (it is live again).
    /// </summary>
    public static async Task RecordMoveAsync(ApplicationDBContext db, string oldPath, string newPath, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var from = PageRedirect.Normalise(oldPath);
        var to = PageRedirect.Normalise(newPath);
        if (from == to)
        {
            return;
        }

        var existing = await db.PageRedirects.Where(r => r.FromPath == from || r.ToPath == from || r.FromPath == to).ToListAsync(cancellationToken);
        foreach (var redirect in existing)
        {
            if (redirect.FromPath == to)
            {
                db.PageRedirects.Remove(redirect);
            }
            else
            {
                redirect.ToPath = to;
            }
        }

        if (!existing.Any(r => r.FromPath == from))
        {
            db.PageRedirects.Add(PageRedirect.Create(from, to, now));
        }
    }

    public void Invalidate()
    {
        cache.Remove(CacheKey);
    }

    public async Task<string?> FindAsync(string path, CancellationToken cancellationToken)
    {
        var map = await cache.GetOrCreateAsync(
            CacheKey,
            async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
                return await db.PageRedirects.AsNoTracking().ToDictionaryAsync(r => r.FromPath, r => r.ToPath, cancellationToken);
            });

        return map!.GetValueOrDefault(PageRedirect.Normalise(path));
    }
}

/// <summary>Sends a 301 for GET requests to an address that moved. Runs before routing.</summary>
public sealed class RedirectMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, Redirects redirects)
    {
        if (HttpMethods.IsGet(context.Request.Method) && MayHaveMoved(context.Request.Path)
            && await redirects.FindAsync(context.Request.Path.Value!, context.RequestAborted) is { } target)
        {
            context.Response.Redirect(target + context.Request.QueryString, permanent: true);
            return;
        }

        await next(context);
    }

    /// <summary>Only content whose address can be renamed is looked up, so other requests skip the cache entirely.</summary>
    private static bool MayHaveMoved(PathString path)
    {
        return path.StartsWithSegments("/case-studies") || path.StartsWithSegments("/blog") || path.StartsWithSegments("/industries");
    }
}
