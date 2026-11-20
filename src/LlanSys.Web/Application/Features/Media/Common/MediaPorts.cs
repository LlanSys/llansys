namespace LlanSys.Web.Application.Features.Media.Common;

/// <summary>Where uploaded files are stored. Implementations: local disk, S3-compatible object storage.</summary>
public interface IMediaStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);

    /// <summary>Null if the file does not exist.</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

/// <summary>Validates an uploaded image by decoding it, then re-encodes it (resized, metadata stripped).</summary>
public interface IImageProcessor
{
    ImageProcessingResult Process(Stream input, ImageProfile profile);
}

public sealed record ImageProcessingResult(bool Ok, string? Error, byte[]? Bytes, string ContentType, int Width, int Height);

/// <summary>Size rules per use. Images are never upscaled.</summary>
public sealed record ImageProfile(string Name, int MaxLongestSide)
{
    public static readonly ImageProfile Screenshot = new("screenshot", 2000);
    public static readonly ImageProfile Photo = new("photo", 1600);
    public static readonly ImageProfile Portrait = new("portrait", 800);
    public static readonly ImageProfile Logo = new("logo", 600);

    public const long MaxUploadBytes = 10 * 1024 * 1024;
    public const int MaxSourcePixels = 40_000_000;
}
