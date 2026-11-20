using LlanSys.Web.Domain.Features.Media;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Media.Common;

public sealed record UploadedImage(Guid Id, string Url, int Width, int Height);

/// <summary>
/// Uploads from a feature's editor. An upload is stored straight away (so the editor can preview it) but stays
/// "pending" until the owning item is saved, which attaches it in the same transaction. Removed or abandoned
/// files are released and deleted by the cleanup worker.
/// </summary>
public sealed class MediaUploads(
    IDbContextFactory<ApplicationDBContext> contextFactory,
    IMediaStorage storage,
    IImageProcessor images,
    TimeProvider clock)
{
    public async Task<AppResponse<UploadedImage>> UploadImageAsync(Stream content, ImageProfile profile, string uploadedBy, CancellationToken cancellationToken)
    {
        // Buffer with a hard cap: the browser-reported size is not trusted.
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > ImageProfile.MaxUploadBytes)
            {
                return AppResponses.Failure<UploadedImage>(new("media.too_large", "Images must be 10 MB or smaller."));
            }

            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        var processed = images.Process(buffer, profile);
        if (!processed.Ok)
        {
            return AppResponses.Failure<UploadedImage>(new("media.invalid", processed.Error!));
        }

        var now = clock.GetUtcNow();
        var key = $"{now:yyyy}/{now:MM}/{Guid.CreateVersion7():N}.webp";
        using (var output = new MemoryStream(processed.Bytes!))
        {
            await storage.SaveAsync(key, output, processed.ContentType, cancellationToken);
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var file = MediaFile.Uploaded(key, processed.ContentType, processed.Width, processed.Height, processed.Bytes!.Length, uploadedBy, now);
        db.MediaFiles.Add(file);
        await db.SaveChangesAsync(cancellationToken);

        return AppResponses.Success(new UploadedImage(file.Id, file.Url, file.Width, file.Height));
    }

    /// <summary>
    /// Inside an owner's save: attaches the files it now uses and releases the ones it stopped using.
    /// Call before SaveChanges on the same context so both happen in one transaction.
    /// </summary>
    /// <returns>False if any id is unknown or belongs to a different owner.</returns>
    public static async Task<bool> SyncAsync(
        ApplicationDBContext db,
        string ownerType,
        Guid ownerId,
        IReadOnlyCollection<Guid> usedIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var used = await db.MediaFiles.Where(m => usedIds.Contains(m.Id)).ToListAsync(cancellationToken);
        if (used.Count != usedIds.Distinct().Count() || used.Any(m => !m.AttachTo(ownerType, ownerId)))
        {
            return false;
        }

        var previous = await db.MediaFiles
            .Where(m => m.OwnerType == ownerType && m.OwnerId == ownerId && m.ReleasedAt == null && !usedIds.Contains(m.Id))
            .ToListAsync(cancellationToken);
        previous.ForEach(m => m.Release(now));
        return true;
    }

    /// <summary>When an owner is deleted: release everything it used.</summary>
    public static Task<int> ReleaseAllAsync(ApplicationDBContext db, string ownerType, Guid ownerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        return db.MediaFiles
            .Where(m => m.OwnerType == ownerType && m.OwnerId == ownerId && m.ReleasedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(m => m.ReleasedAt, now), cancellationToken);
    }
}
