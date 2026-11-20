using System.Text.RegularExpressions;
using AngleSharp.Css.Dom;
using Ganss.Xss;

namespace LlanSys.Web.SharedKernel.RichText;

/// <summary>
/// The only gate rich text passes through before it is stored: anything outside a small allowlist (headings,
/// paragraphs, emphasis, lists, quotes, links) is removed, including scripts, styles, iframes, images and event
/// attributes. Stored HTML is therefore safe to render as-is.
/// </summary>
public static partial class RichTextSanitizer
{
    /// <summary>Recorded with the content so a future format change can be migrated deliberately.</summary>
    public const string Format = "html-allowlist-v1";

    public const int MaxLength = 50_000;

    private static readonly HtmlSanitizer Sanitizer = Create();

    public static string Sanitize(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        // Quill 2 writes &nbsp; for every space in getSemanticHTML; turn them back into normal spaces.
        var cleaned = Sanitizer.Sanitize(html.Replace("&nbsp;", " ", StringComparison.Ordinal)).Trim();
        return IsEmpty(cleaned) ? string.Empty : cleaned;
    }

    /// <summary>True for editor output that has no visible text (e.g. "&lt;p&gt;&lt;br&gt;&lt;/p&gt;").</summary>
    public static bool IsEmpty(string? html)
    {
        return string.IsNullOrWhiteSpace(html) || string.IsNullOrWhiteSpace(Tags().Replace(html, string.Empty));
    }

    private static HtmlSanitizer Create()
    {
        var sanitizer = new HtmlSanitizer(new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "p", "br", "h2", "h3", "strong", "b", "em", "i", "u", "ol", "ul", "li", "blockquote", "a" },
            AllowedAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "href" },
            AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "http", "https", "mailto", "tel" },
            UriAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "href" },
            AllowedCssProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            AllowedAtRules = new HashSet<CssRuleType>()
        });
        // Keep the text of unknown wrappers (pasted <div>, <span>) but drop code and media entirely, including
        // the text inside them, so "<script>alert(1)</script>" leaves nothing behind.
        sanitizer.KeepChildNodes = true;
        sanitizer.RemovingTag += (_, e) =>
        {
            if (e.Tag.TagName is "SCRIPT" or "STYLE" or "IFRAME" or "OBJECT" or "EMBED" or "NOSCRIPT" or "TEMPLATE" or "SVG" or "MATH" or "TEXTAREA" or "SELECT")
            {
                e.Tag.TextContent = string.Empty;
            }
        };

        // Links open normally but never give the target page a handle back to ours.
        sanitizer.PostProcessNode += (_, e) =>
        {
            if (e.Node is AngleSharp.Dom.IElement { TagName: "A" } link)
            {
                link.SetAttribute("rel", "noopener noreferrer nofollow");
            }
        };
        return sanitizer;
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();
}
