using System.Text;
using LlanSys.Web.Application.Features.Media.Common;
using LlanSys.Web.Infrastructure.Features.Media;
using SkiaSharp;

namespace LlanSys.Tests.Unit.Infrastructure;

public sealed class ImageProcessorTests
{
    private readonly SkiaImageProcessor processor = new();

    [Fact]
    public void RealImagesAreShrunkAndReEncodedAsWebP()
    {
        using var png = Png(3000, 1500);

        var result = processor.Process(png, ImageProfile.Screenshot);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("image/webp", result.ContentType);
        Assert.Equal((2000, 1000), (result.Width, result.Height));
        Assert.Equal("RIFF", Encoding.ASCII.GetString(result.Bytes!, 0, 4));
    }

    [Fact]
    public void SmallImagesAreNeverUpscaled()
    {
        using var png = Png(300, 200);

        var result = processor.Process(png, ImageProfile.Screenshot);

        Assert.Equal((300, 200), (result.Width, result.Height));
    }

    [Theory]
    [InlineData("just some text pretending to be an image.png")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [InlineData("%PDF-1.7 fake pdf")]
    public void NonImagesAndSvgAreRefused(string content)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        var result = processor.Process(stream, ImageProfile.Photo);

        Assert.False(result.Ok);
        Assert.Contains("JPEG, PNG or WebP", result.Error, StringComparison.Ordinal);
    }

    private static MemoryStream Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.SteelBlue);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return new MemoryStream(data.ToArray());
    }
}
