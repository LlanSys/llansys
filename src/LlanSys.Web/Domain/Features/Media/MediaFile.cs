namespace LlanSys.Web.Domain.Features.Media;

/// <summary>
/// A file uploaded inside one feature's editor (a product screenshot, a team photo, a case study image).
/// It is not a shared library item: it belongs to exactly one owner, and is deleted when that owner no longer
/// uses it. Until the owner is saved it is "pending"; pending files that are never saved are cleaned up.
/// </summary>
public sealed class MediaFile
{
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromHours(24);

    private MediaFile()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    /// <summary>Storage key, e.g. 2026/11/0193….webp. Never derived from the uploaded file name.</summary>
    public string Key { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public int Width
    {
        get; private set;
    }

    public int Height
    {
        get; private set;
    }

    public long Bytes
    {
        get; private set;
    }

    /// <summary>Kind of owner (e.g. "product", "team-member"), or null while pending or released.</summary>
    public string? OwnerType
    {
        get; private set;
    }

    public Guid? OwnerId
    {
        get; private set;
    }

    public string UploadedBy { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt
    {
        get; private set;
    }

    /// <summary>When the owner stopped using it; the cleanup worker then deletes the stored file.</summary>
    public DateTimeOffset? ReleasedAt
    {
        get; private set;
    }

    public static MediaFile Uploaded(string key, string contentType, int width, int height, long bytes, string uploadedBy, DateTimeOffset now)
    {
        return new MediaFile
        {
            Id = Guid.CreateVersion7(),
            Key = key,
            ContentType = contentType,
            Width = width,
            Height = height,
            Bytes = bytes,
            UploadedBy = uploadedBy,
            CreatedAt = now
        };
    }

    public bool IsPending => OwnerId is null && ReleasedAt is null;

    /// <summary>Attaches a pending upload to its owner. A file can never move to a different owner.</summary>
    public bool AttachTo(string ownerType, Guid ownerId)
    {
        if (OwnerId == ownerId && OwnerType == ownerType)
        {
            return true;
        }

        if (!IsPending)
        {
            return false;
        }

        OwnerType = ownerType;
        OwnerId = ownerId;
        return true;
    }

    public void Release(DateTimeOffset now)
    {
        ReleasedAt ??= now;
    }

    public string Url => "/media/" + Key;
}
