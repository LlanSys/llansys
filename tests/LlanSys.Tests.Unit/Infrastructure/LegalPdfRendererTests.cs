using System.Text;
using LlanSys.Web.Infrastructure.Features.Pdf;

namespace LlanSys.Tests.Unit.Infrastructure;

public sealed class LegalPdfRendererTests
{
    private const string AllAllowedTags =
        "<blockquote><p><strong>In short.</strong> A summary with <em>emphasis</em> and <u>underline</u>.</p></blockquote>" +
        "<h2>1. Heading</h2><p>1.1 A paragraph with a <a href=\"https://llansys.com/terms\">link</a> and a line<br>break.</p>" +
        "<h3>1.2 Sub-heading</h3><ul><li><strong>Bold lead</strong>: bullet text.</li><li><p>Paragraph in an item</p><ol><li>Nested one</li><li>Nested two</li></ol></li></ul>" +
        "<ol><li>First</li><li>Second</li></ol><p><a href=\"relative\">relative link stays text</a></p>";

    static LegalPdfRendererTests()
    {
        new Microsoft.Extensions.DependencyInjection.ServiceCollection().AddPdf();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RendersEveryAllowedTagAsAPdf(bool isDraft)
    {
        var pdf = Render(AllAllowedTags, isDraft);

        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.True(pdf.Length > 2_000);
    }

    [Fact]
    public void LongDocumentsRunOverSeveralPages()
    {
        var html = string.Concat(Enumerable.Range(1, 200).Select(i => $"<p>{i}. Clause text that fills the page.</p>"));

        Assert.True(Render(html, isDraft: false).Length > Render("<p>Short.</p>", isDraft: false).Length);
    }

    private static byte[] Render(string html, bool isDraft)
    {
        var pdf = new LegalPdfRenderer().Render(new LegalPdfContent(
            "Payments and collections addendum",
            html,
            "LlanSys Limited",
            "https://llansys.com/legal/payments",
            isDraft ? null : 3,
            isDraft ? null : new DateOnly(2026, 12, 1),
            isDraft,
            new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero)));

        var sample = Environment.GetEnvironmentVariable("LLANSYS_PDF_SAMPLE_DIR");
        if (!string.IsNullOrEmpty(sample))
        {
            File.WriteAllBytes(Path.Combine(sample, isDraft ? "legal-draft.pdf" : "legal-published.pdf"), pdf);
        }

        return pdf;
    }
}
