using LlanSys.Web.SharedKernel.RichText;

namespace LlanSys.Tests.Unit.SharedKernel;

public sealed class RichTextSanitizerTests
{
    [Theory]
    [InlineData("<p>Hi<script>alert(1)</script></p>", "<script")]
    [InlineData("<p onclick=\"steal()\">Hi</p>", "onclick")]
    [InlineData("<p>Hi<img src=x onerror=alert(1)></p>", "<img")]
    [InlineData("<iframe src=\"https://evil.example\"></iframe><p>Hi</p>", "<iframe")]
    [InlineData("<p style=\"position:fixed\">Hi</p>", "style")]
    [InlineData("<a href=\"javascript:alert(1)\">x</a>", "javascript:")]
    [InlineData("<p>Hi</p><style>body{display:none}</style>", "<style")]
    public void DangerousMarkupIsRemoved(string input, string forbidden)
    {
        Assert.DoesNotContain(forbidden, RichTextSanitizer.Sanitize(input), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CodeIsDroppedWithItsTextButWrapperTextIsKept()
    {
        var html = RichTextSanitizer.Sanitize("<div><span>Pasted text</span></div><script>alert(1)</script><style>p{}</style>");

        Assert.Contains("Pasted text", html, StringComparison.Ordinal);
        Assert.DoesNotContain("alert", html, StringComparison.Ordinal);
        Assert.DoesNotContain("p{}", html, StringComparison.Ordinal);
    }

    [Fact]
    public void AllowedFormattingIsKept()
    {
        var html = RichTextSanitizer.Sanitize("<h2>Title</h2><p><strong>Bold</strong> and <em>italic</em></p><ul><li>One</li></ul><blockquote>Quote</blockquote>");

        Assert.Contains("<h2>Title</h2>", html, StringComparison.Ordinal);
        Assert.Contains("<strong>Bold</strong>", html, StringComparison.Ordinal);
        Assert.Contains("<li>One</li>", html, StringComparison.Ordinal);
        Assert.Contains("<blockquote>Quote</blockquote>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void LinksAreKeptButCannotControlTheOpener()
    {
        var html = RichTextSanitizer.Sanitize("<p><a href=\"https://llansys.co.ke\" target=\"_blank\">site</a></p>");

        Assert.Contains("href=\"https://llansys.co.ke\"", html, StringComparison.Ordinal);
        Assert.Contains("rel=\"noopener noreferrer nofollow\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("target", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<p><br></p>")]
    [InlineData("<p> </p><p></p>")]
    public void EditorOutputWithoutTextCountsAsEmpty(string? html)
    {
        Assert.Equal(string.Empty, RichTextSanitizer.Sanitize(html));
        Assert.True(RichTextSanitizer.IsEmpty(html));
    }

    [Fact]
    public void QuillNonBreakingSpacesBecomeNormalSpaces()
    {
        Assert.Equal("<p>Hello world</p>", RichTextSanitizer.Sanitize("<p>Hello&nbsp;world</p>"));
    }
}
