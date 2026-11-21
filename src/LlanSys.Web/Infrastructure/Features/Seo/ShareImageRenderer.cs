using System.Globalization;
using SkiaSharp;

namespace LlanSys.Web.Infrastructure.Features.Seo;

/// <summary>
/// Draws the 1200×630 images shown when a page is shared on WhatsApp, LinkedIn, X or Facebook: brand mark, the
/// page title and a subtitle on the page's accent colour. Uses the bundled Open Sans so the result is identical in
/// the Linux container, which has no system fonts.
/// </summary>
public sealed class ShareImageRenderer : IDisposable
{
    public const int Width = 1200;
    public const int Height = 630;

    private readonly SKTypeface typeface = LoadTypeface();

    public byte[] Render(string title, string? subtitle, string accentHex, string siteHost)
    {
        var accent = SKColor.TryParse(accentHex, out var parsed) ? parsed : new SKColor(0x1e, 0x3a, 0x8a);

        using var surface = SKSurface.Create(new SKImageInfo(Width, Height));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(0x0f, 0x17, 0x2a));

        using (var band = new SKPaint { Color = accent, IsAntialias = true })
        using (var glow = new SKPaint { Color = accent.WithAlpha(60), IsAntialias = true })
        {
            canvas.DrawRect(0, 0, 24, Height, band);
            canvas.DrawCircle(Width - 120, 110, 260, glow);
        }

        using var brandFont = new SKFont(typeface, 44);
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var accentPaint = new SKPaint { Color = Lighten(accent), IsAntialias = true };
        canvas.DrawText("Llan", 80, 110, SKTextAlign.Left, brandFont, white);
        canvas.DrawText("Sys", 80 + brandFont.MeasureText("Llan"), 110, SKTextAlign.Left, brandFont, accentPaint);

        using var titleFont = new SKFont(typeface, title.Length > 40 ? 58 : 72) { Embolden = true };
        var y = 250f;
        foreach (var line in Wrap(title, titleFont, Width - 180).Take(3))
        {
            canvas.DrawText(line, 80, y, SKTextAlign.Left, titleFont, white);
            y += titleFont.Size * 1.2f;
        }

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            using var subFont = new SKFont(typeface, 34);
            using var soft = new SKPaint { Color = new SKColor(0xcb, 0xd5, 0xe1), IsAntialias = true };
            y += 20;
            foreach (var line in Wrap(subtitle, subFont, Width - 180).Take(2))
            {
                canvas.DrawText(line, 80, y, SKTextAlign.Left, subFont, soft);
                y += subFont.Size * 1.35f;
            }
        }

        using var footFont = new SKFont(typeface, 28);
        canvas.DrawText(siteHost, 80, Height - 60, SKTextAlign.Left, footFont, accentPaint);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Square brand mark used as the organisation logo in search-engine data.</summary>
    public byte[] RenderLogo()
    {
        using var surface = SKSurface.Create(new SKImageInfo(512, 512));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(0x1e, 0x3a, 0x8a));
        using var font = new SKFont(typeface, 300) { Embolden = true };
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawText("L", 256, 360, SKTextAlign.Center, font, white);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public void Dispose()
    {
        typeface.Dispose();
    }

    private static IEnumerable<string> Wrap(string text, SKFont font, float maxWidth)
    {
        var line = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = line.Length == 0 ? word : string.Create(CultureInfo.InvariantCulture, $"{line} {word}");
            if (font.MeasureText(candidate) > maxWidth && line.Length > 0)
            {
                yield return line;
                line = word;
            }
            else
            {
                line = candidate;
            }
        }

        if (line.Length > 0)
        {
            yield return line;
        }
    }

    private static SKColor Lighten(SKColor c)
    {
        return new((byte)((c.Red + 255) / 2), (byte)((c.Green + 255) / 2), (byte)((c.Blue + 255) / 2));
    }

    private static SKTypeface LoadTypeface()
    {
        using var stream = typeof(ShareImageRenderer).Assembly.GetManifestResourceStream("LlanSys.ShareImageFont.ttf")
            ?? throw new InvalidOperationException("Share image font is missing from the build.");
        return SKTypeface.FromStream(stream) ?? throw new InvalidOperationException("Share image font could not be loaded.");
    }
}
