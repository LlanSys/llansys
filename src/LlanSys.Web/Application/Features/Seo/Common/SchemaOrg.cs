using System.Globalization;
using LlanSys.Web.Application.Features.Company.Public.GetCompany;
using LlanSys.Web.Application.Features.Products.Public.GetProductDetail;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Features.Proof;

namespace LlanSys.Web.Application.Features.Seo.Common;

/// <summary>
/// schema.org data that search engines use for rich results. Built only from published content and the company
/// details staff entered; empty details are left out rather than guessed.
/// </summary>
public static class SchemaOrg
{
    public static string Origin(IConfiguration configuration)
    {
        return (configuration["PublicSite:PublicOrigin"] ?? string.Empty).TrimEnd('/');
    }

    public static Dictionary<string, object?> Organization(string origin, PublicCompanyDetails details)
    {
        var org = new Dictionary<string, object?>
        {
            ["@type"] = "Organization",
            ["@id"] = $"{origin}/#organization",
            ["name"] = details.TradingName ?? "LlanSys",
            ["url"] = $"{origin}/",
            ["logo"] = $"{origin}/og/logo.png"
        };
        AddIf(org, "legalName", details.LegalName);
        AddIf(org, "email", details.Email);
        AddIf(org, "telephone", details.Phone);
        if (details.Address is not null)
        {
            org["address"] = new Dictionary<string, object?> { ["@type"] = "PostalAddress", ["streetAddress"] = details.Address, ["addressCountry"] = "KE" };
        }

        if (details.SocialLinks.Count > 0)
        {
            org["sameAs"] = details.SocialLinks.Values.ToArray();
        }

        return org;
    }

    public static Dictionary<string, object?> WebSite(string origin)
    {
        return new()
        {
            ["@type"] = "WebSite",
            ["@id"] = $"{origin}/#website",
            ["name"] = "LlanSys",
            ["url"] = $"{origin}/",
            ["publisher"] = new Dictionary<string, object?> { ["@id"] = $"{origin}/#organization" }
        };
    }

    public static Dictionary<string, object?> SoftwareApplication(string origin, ProductDetailView p)
    {
        var app = new Dictionary<string, object?>
        {
            ["@type"] = "SoftwareApplication",
            ["name"] = p.Name,
            ["description"] = p.Summary,
            ["url"] = $"{origin}/products/{p.Slug}",
            ["image"] = $"{origin}/og/product/{p.Slug}.png",
            ["applicationCategory"] = "BusinessApplication",
            ["operatingSystem"] = "Web browser",
            ["publisher"] = new Dictionary<string, object?> { ["@id"] = $"{origin}/#organization" }
        };

        // Prices are only described to search engines when staff chose to show them as final.
        var priced = p.PricingTiers.Where(t => t.MonthlyPriceKes is not null).ToList();
        if (p.PricingDisplay == PricingDisplay.ShowPrices && priced.Count > 0)
        {
            app["offers"] = priced.Select(t => new Dictionary<string, object?>
            {
                ["@type"] = "Offer",
                ["name"] = t.Name,
                ["price"] = t.MonthlyPriceKes!.Value.ToString("0.##", CultureInfo.InvariantCulture),
                ["priceCurrency"] = "KES"
            })
                .ToArray();
        }

        return app;
    }

    public static Dictionary<string, object?>? FaqPage(IReadOnlyList<ProductFaq> faqs)
    {
        return faqs.Count == 0 ? null : new Dictionary<string, object?>
        {
            ["@type"] = "FAQPage",
            ["mainEntity"] = faqs.Select(f => new Dictionary<string, object?>
            {
                ["@type"] = "Question",
                ["name"] = f.Question,
                ["acceptedAnswer"] = new Dictionary<string, object?> { ["@type"] = "Answer", ["text"] = f.Answer }
            })
                .ToArray()
        };
    }

    public static Dictionary<string, object?> Article(string origin, CaseStudy study)
    {
        return new()
        {
            ["@type"] = "Article",
            ["headline"] = study.Title,
            ["description"] = study.Summary,
            ["url"] = $"{origin}/case-studies/{study.Slug}",
            ["image"] = $"{origin}/og/case-study/{study.Slug}.png",
            ["datePublished"] = study.PublishedAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["dateModified"] = study.UpdatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["author"] = new Dictionary<string, object?> { ["@id"] = $"{origin}/#organization" },
            ["publisher"] = new Dictionary<string, object?> { ["@id"] = $"{origin}/#organization" }
        };
    }

    public static Dictionary<string, object?> BlogPosting(string origin, Domain.Features.Blog.BlogPost post)
    {
        var result = new Dictionary<string, object?>
        {
            ["@type"] = "BlogPosting",
            ["headline"] = post.Title,
            ["description"] = post.Summary,
            ["url"] = $"{origin}/blog/{post.Slug}",
            ["image"] = post.Images.FirstOrDefault() is { } cover && Uri.TryCreate(new Uri(origin + "/"), cover.Url, out var absolute)
                ? absolute.ToString()
                : $"{origin}/og/blog/{post.Slug}.png",
            ["datePublished"] = post.PublishedAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["dateModified"] = post.UpdatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["author"] = new Dictionary<string, object?> { ["@type"] = "Person", ["name"] = post.AuthorName },
            ["publisher"] = new Dictionary<string, object?> { ["@id"] = $"{origin}/#organization" }
        };
        if (post.Tags.Count > 0)
        {
            result["keywords"] = string.Join(", ", post.Tags);
        }

        return result;
    }

    public static Dictionary<string, object?> Breadcrumbs(string origin, params (string Name, string Path)[] items)
    {
        return new()
        {
            ["@type"] = "BreadcrumbList",
            ["itemListElement"] = items.Select((item, index) => new Dictionary<string, object?>
            {
                ["@type"] = "ListItem",
                ["position"] = index + 1,
                ["name"] = item.Name,
                ["item"] = origin + item.Path
            })
                .ToArray()
        };
    }

    private static void AddIf(Dictionary<string, object?> target, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            target[key] = value;
        }
    }
}
