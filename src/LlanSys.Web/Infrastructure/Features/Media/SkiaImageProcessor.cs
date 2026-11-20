using LlanSys.Web.Application.Features.Media.Common;
using SkiaSharp;

namespace LlanSys.Web.Infrastructure.Features.Media;

/// <summary>
/// Accepts only real JPEG, PNG or WebP images (decided by decoding, not by name or browser type), corrects phone
/// rotation, shrinks to the profile's size and re-encodes as WebP. Re-encoding drops metadata such as GPS location.
/// SVG and animated formats are refused.
/// </summary>
public sealed class SkiaImageProcessor : IImageProcessor
{
    private static readonly SKEncodedImageFormat[] Allowed = [SKEncodedImageFormat.Jpeg, SKEncodedImageFormat.Png, SKEncodedImageFormat.Webp];

    public ImageProcessingResult Process(Stream input, ImageProfile profile)
    {
        using var data = SKData.Create(input);
        using var codec = data is null ? null : SKCodec.Create(data);
        if (codec is null || !Allowed.Contains(codec.EncodedFormat))
        {
            return Fail("Upload a JPEG, PNG or WebP image.");
        }

        if ((long)codec.Info.Width * codec.Info.Height > ImageProfile.MaxSourcePixels)
        {
            return Fail("That image is too large in dimensions. Use one under 40 megapixels.");
        }

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
        {
            return Fail("That image could not be read. Try saving it again as JPEG or PNG.");
        }

        using var upright = Orient(decoded, codec.EncodedOrigin);
        var scale = Math.Min(1.0, profile.MaxLongestSide / (double)Math.Max(upright.Width, upright.Height));
        var width = Math.Max(1, (int)Math.Round(upright.Width * scale));
        var height = Math.Max(1, (int)Math.Round(upright.Height * scale));

        using var resized = scale < 1.0
            ? upright.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell))
            : upright.Copy();
        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, 82);

        return new ImageProcessingResult(true, null, encoded.ToArray(), "image/webp", width, height);
    }

    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
        {
            return source.Copy();
        }

        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var result = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height);
        using var canvas = new SKCanvas(result);
        switch (origin)
        {
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, source.Width / 2f, source.Height / 2f);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(result.Width, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, result.Height);
                canvas.RotateDegrees(270);
                break;
            default:
                break;
        }

        using (var image = SKImage.FromBitmap(source))
        {
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        }

        return result;
    }

    private static ImageProcessingResult Fail(string error)
    {
        return new(false, error, null, string.Empty, 0, 0);
    }
}
