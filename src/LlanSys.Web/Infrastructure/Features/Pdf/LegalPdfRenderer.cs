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
/// Renders a legal document as an A4 PDF: LlanSys wordmark, title and version, the document body, a footer with
/// version, URL and page numbers on every page, and a DRAFT watermark for drafts. The body is built from the
/// small tag set the rich-text sanitiser allows (p, br, h2, h3, strong/b, em/i, u, ol, ul, li, blockquote, a).
/// </summary>
public sealed partial class LegalPdfRenderer
{
    private const string Ink = "#111827";
    private const string Muted = "#4b5563";
    private const string Accent = "#2563eb";
    private const string Navy = "#1e3a8a";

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
                row.RelativeItem().Text(t =>
                {
                    t.Span("Llan").FontSize(16).Bold().FontColor(Navy);
                    t.Span("Sys").FontSize(16).Bold().FontColor(Accent);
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
