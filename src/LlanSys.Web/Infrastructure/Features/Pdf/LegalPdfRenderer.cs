using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using IElement = AngleSharp.Dom.IElement;

namespace LlanSys.Web.Infrastructure.Features.Pdf;

/// <summary>What goes on a legal PDF. Html is already sanitised (see RichTextSanitizer).</summary>
public sealed record LegalPdfContent(
    string Title,
    string Html,
    string? LegalName,
    string Url,
    int? VersionNumber,
    DateOnly? EffectiveFrom,
    bool IsDraft,
    DateTimeOffset GeneratedAt);

/// <summary>
/// Renders a legal document as an A4 PDF: LlanSys seal and wordmark, title and version, the document body, a footer with
/// version, URL and page numbers on every page, and a DRAFT watermark for drafts. The body is built from the
/// small tag set the rich-text sanitiser allows (p, br, h2, h3, strong/b, em/i, u, ol, ul, li, blockquote, a).
/// </summary>
public sealed partial class LegalPdfRenderer
{
    private const string Ink = "#111827";
    private const string Muted = "#4b5563";
    private const string Accent = "#2563eb";
    private const string Navy = "#1e3a8a";

    /// <summary>The outlined "ls" icon (wwwroot/brand/llansys-logo.svg).</summary>
    private const string Seal = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="2.4 2.4 43.2 43.2"><rect x="4" y="4" width="40" height="40" rx="9.5" fill="none" stroke="#111827" stroke-width="3.2"/><path d="M11.6 13.7 A1.9 1.9 0 0 1 15.4 13.7 V30.1 C15.4 31.6 16.2 32.3 17.7 32.3 H18.4 A1.85 1.85 0 0 1 18.4 36.0 H17.4 C13.5 36.0 11.6 33.9 11.6 29.9 Z" fill="#111827"/><path d="M35.1 19.9 A1.65 1.65 0 0 1 32.5 21.9 C31.6 20.9 30.4 20.5 29.0 20.5 C27.0 20.5 26.0 21.4 26.0 22.7 C26.0 24.2 27.3 24.8 30.4 25.5 C34.4 26.4 36.4 28.0 36.4 31.2 C36.4 34.4 33.6 36.2 29.4 36.2 C26.4 36.2 24.2 35.3 22.8 33.7 A1.65 1.65 0 0 1 25.4 31.7 C26.4 32.7 27.7 33.1 29.4 33.1 C31.7 33.1 33.0 32.2 33.0 30.8 C33.0 29.3 31.7 28.7 28.5 28.0 C24.6 27.1 22.8 25.5 22.8 22.5 C22.8 19.3 25.4 17.4 29.2 17.4 C32.0 17.4 34.0 18.4 35.1 19.9 Z" fill="#2563eb"/></svg>
        """;

    public byte[] Render(LegalPdfContent content)
    {
        var body = new HtmlParser().ParseDocument($"<body>{content.Html}</body>").Body!;
        var owner = string.IsNullOrWhiteSpace(content.LegalName) ? "LlanSys" : content.LegalName;
        var meta = content.IsDraft
            ? $"DRAFT for review, generated {content.GeneratedAt.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}. Not in force."
            : $"Version {content.VersionNumber}, effective from {content.EffectiveFrom?.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}";

        return QuestPDF.Fluent.Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(18, Unit.Millimetre);
            page.MarginVertical(16, Unit.Millimetre);
            page.DefaultTextStyle(t => t.FontSize(10.5f).FontColor(Ink).LineHeight(1.35f));

            if (content.IsDraft)
            {
                page.Background().AlignCenter().AlignMiddle().Rotate(-35)
                    .Text("DRAFT")
                    .FontSize(110)
                    .Bold()
                    .FontColor("#f6d5d5");
            }

            page.Header().PaddingBottom(10).BorderBottom(1.5f).BorderColor(Navy).PaddingBottom(4).Row(row =>
            {
                row.ConstantItem(20).Height(20).Svg(Seal);
                row.RelativeItem().PaddingLeft(7).AlignMiddle().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(15).SemiBold().LetterSpacing(0.06f));
                    t.Span("Llan").FontColor(Ink);
                    t.Span("Sys").FontColor(Accent);
                });
                row.AutoItem().AlignBottom().Text(owner).FontSize(8.5f).FontColor(Muted);
            });

            page.Content().PaddingTop(10).Column(column =>
            {
                column.Spacing(6);
                column.Item().Text(content.Title).FontSize(20).Bold().FontColor(Navy);
                column.Item().PaddingBottom(6).Text(meta).FontSize(9).FontColor(content.IsDraft ? "#b91c1c" : Muted);
                Blocks(column, body.ChildNodes);
            });

            page.Footer().BorderTop(0.5f).BorderColor("#d1d5db").PaddingTop(4).Row(row =>
            {
                row.RelativeItem().Text($"{owner} · {content.Title} · {meta} · {content.Url}").FontSize(7.5f).FontColor(Muted);
                row.AutoItem().PaddingLeft(8).Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Muted));
                    t.Span("Page ");
                    t.CurrentPageNumber();
                    t.Span(" of ");
                    t.TotalPages();
                });
            });
        }))
            .WithMetadata(new DocumentMetadata
            {
                Title = content.Title,
                Author = owner,
                Creator = "LlanSys legal PDF export",
                CreationDate = content.GeneratedAt,
                ModifiedDate = content.GeneratedAt
            })
            .GeneratePdf();
    }

    private static void Blocks(ColumnDescriptor column, INodeList nodes)
    {
        foreach (var node in nodes)
        {
            if (node is not IElement element)
            {
                if (!string.IsNullOrWhiteSpace(node.TextContent))
                {
                    column.Item().Text(t => Inline(t, node, default));
                }

                continue;
            }

            switch (element.LocalName)
            {
                case "h2":
                    column.Item().PaddingTop(8).Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(13.5f).FontColor(Navy));
                        Inline(t, element, new(Bold: true));
                    });
                    break;
                case "h3":
                    column.Item().PaddingTop(4).Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(11.5f));
                        Inline(t, element, new(Bold: true));
                    });
                    break;
                case "ul":
                case "ol":
                    List(column, element);
                    break;
                case "blockquote":
                    column.Item().Background("#eff6ff").BorderLeft(3).BorderColor(Accent).Padding(8)
                        .Column(inner =>
                        {
                            inner.Spacing(4);
                            Blocks(inner, element.ChildNodes);
                        });
                    break;
                default:
                    if (!string.IsNullOrWhiteSpace(element.TextContent))
                    {
                        column.Item().Text(t => Inline(t, element, default));
                    }

                    break;
            }
        }
    }

    private static void List(ColumnDescriptor column, IElement list)
    {
        var ordered = list.LocalName == "ol";
        var number = 0;
        column.Item().PaddingLeft(4).Column(items =>
        {
            items.Spacing(3);
            foreach (var item in list.Children.Where(c => c.LocalName == "li"))
            {
                number++;
                var marker = ordered ? $"{number}." : "•";
                items.Item().Row(row =>
                {
                    row.ConstantItem(18).Text(marker);
                    row.RelativeItem().Column(inner =>
                    {
                        inner.Spacing(3);

                        // A list item holds text and inline tags, and sometimes paragraphs or a nested list.
                        if (item.Children.Any(c => c.LocalName is "p" or "ul" or "ol" or "blockquote"))
                        {
                            Blocks(inner, item.ChildNodes);
                        }
                        else
                        {
                            inner.Item().Text(t => Inline(t, item, default));
                        }
                    });
                });
            }
        });
    }

    private readonly record struct InlineStyle(bool Bold = false, bool Italic = false, bool Underline = false);

    private static void Inline(TextDescriptor text, INode node, InlineStyle style)
    {
        foreach (var child in node.ChildNodes)
        {
            switch (child)
            {
                case IText t:
                    Apply(text.Span(Collapse(t.Data)), style);
                    break;
                case IElement e when e.LocalName == "br":
                    text.Span("\n");
                    break;
                case IElement e when e.LocalName == "a":
                    var href = e.GetAttribute("href");
                    if (!string.IsNullOrWhiteSpace(href) && Uri.TryCreate(href, UriKind.Absolute, out _))
                    {
                        Apply(text.Hyperlink(Collapse(e.TextContent), href), style).FontColor(Accent).Underline();
                    }
                    else
                    {
                        Inline(text, e, style);
                    }

                    break;
                case IElement e:
                    var nested = e.LocalName switch
                    {
                        "strong" or "b" => style with { Bold = true },
                        "em" or "i" => style with { Italic = true },
                        "u" => style with { Underline = true },
                        _ => style
                    };
                    Inline(text, e, nested);
                    break;
            }
        }
    }

    private static TextSpanDescriptor Apply(TextSpanDescriptor span, InlineStyle style)
    {
        if (style.Bold)
        {
            span.Bold();
        }

        if (style.Italic)
        {
            span.Italic();
        }

        if (style.Underline)
        {
            span.Underline();
        }

        return span;
    }

    private static string Collapse(string value)
    {
        return Whitespace().Replace(value, " ");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
