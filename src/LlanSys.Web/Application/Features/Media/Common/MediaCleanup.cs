using LlanSys.Web.Domain.Features.Media;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Media.Common;

/// <summary>
/// Deletes stored files nobody uses any more: uploads never saved within <see cref="MediaFile.PendingLifetime"/>,
/// and files their owner released. The database row is removed only after the stored file is gone.
/// </summary>
public sealed class MediaCleanup(IDbContextFactory<ApplicationDBContext> contextFactory, IMediaStorage storage, TimeProvider clock, ILogger<MediaCleanup> logger)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var abandonedBefore = clock.GetUtcNow() - MediaFile.PendingLifetime;

        var unused = await db.MediaFiles
            .Where(m => m.ReleasedAt != null || (m.OwnerId == null && m.CreatedAt < abandonedBefore))
            .OrderBy(m => m.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);

        foreach (var file in unused)
        {
            try
            {
                await storage.DeleteAsync(file.Key, cancellationToken);
                db.MediaFiles.Remove(file);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                MediaLog.DeleteFailed(logger, file.Key, ex);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return unused.Count;
    }
}

internal static partial class MediaLog
{
    [LoggerMessage(EventId = 8001, Level = LogLevel.Warning, Message = "Could not delete stored media {Key}; will retry")]
    public static partial void DeleteFailed(ILogger logger, string key, Exception exception);
}
