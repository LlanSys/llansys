using FluentValidation;
using LlanSys.Web.Application.Features.Content.Common;
using LlanSys.Web.Application.Features.Media.Common;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Shared;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Products.Admin.SaveProduct;

public sealed class ProductEditorModel
{
    public Guid? Id
    {
        get; set;
    }

    public uint Version
    {
        get; set;
    }

    public string Slug { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Tagline { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string ProblemStatement { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string AccentColor { get; set; } = "#2563eb";
    public ProductStatus Status { get; set; } = ProductStatus.ComingSoon;
    public PublicationStatus Publication { get; set; } = PublicationStatus.Draft;

    public int DisplayOrder
    {
        get; set;
    }

    public string? DemoKey
    {
        get; set;
    }

    public bool TrialEnabled
    {
        get; set;
    }

    public string? SeoTitle
    {
        get; set;
    }

    public string? SeoDescription
    {
        get; set;
    }

    public List<FeatureRow> Features { get; set; } = [];
    public List<ModuleRow> Modules { get; set; } = [];
    public List<PricingRow> PricingTiers { get; set; } = [];
    public List<FaqRow> Faqs { get; set; } = [];

    public List<ImageRow> Images { get; set; } = [];

    public PricingDisplay PricingDisplay { get; set; } = PricingDisplay.ConfirmedAtLaunch;

    /// <summary>Hosted demo of the real product (https), or empty.</summary>
    public string? LiveDemoUrl
    {
        get; set;
    }

    /// <summary>Shown with the live demo link, e.g. "Sign in with demo@llansys.com / demo".</summary>
    public string? LiveDemoNote
    {
        get; set;
    }

    public sealed class ImageRow
    {
        public Guid MediaId
        {
            get; set;
        }

        public string Url { get; set; } = string.Empty;

        public string Alt { get; set; } = string.Empty;

        public string? Caption
        {
            get; set;
        }

        public bool IsHero
        {
            get; set;
        }
    }

    public sealed class FeatureRow
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Icon { get; set; } = string.Empty;
    }

    public sealed class ModuleRow
    {
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public ProductStatus Status { get; set; } = ProductStatus.ComingSoon;
    }

    public sealed class PricingRow
    {
        public string Name { get; set; } = string.Empty;

        public decimal? MonthlyPriceKes
        {
            get; set;
        }

        public string Unit { get; set; } = "per month";
        public string Description { get; set; } = string.Empty;

        /// <summary>One included item per line.</summary>
        public string Includes { get; set; } = string.Empty;

        public bool Highlighted
        {
            get; set;
        }
    }

    public sealed class FaqRow
    {
        public string Question { get; set; } = string.Empty;
        public string Answer { get; set; } = string.Empty;
    }
}

public sealed class ProductEditorValidator : AbstractValidator<ProductEditorModel>
{
    public ProductEditorValidator()
    {
        RuleFor(m => m.Slug).Must(ProductRules.IsValidSlug).WithMessage("Use lowercase letters, digits and hyphens, e.g. llanpay.");
        RuleFor(m => m.Name).NotEmpty().MaximumLength(80);
        RuleFor(m => m.Tagline).NotEmpty().MaximumLength(160);
        RuleFor(m => m.Summary).NotEmpty().MaximumLength(600);
        RuleFor(m => m.ProblemStatement).NotEmpty().MaximumLength(1200);
        RuleFor(m => m.Audience).NotEmpty().MaximumLength(300);
        RuleFor(m => m.AccentColor).Matches("^#[0-9a-fA-F]{6}$").WithMessage("Use a hex colour, e.g. #2563eb.");
        RuleFor(m => m.DemoKey).MaximumLength(40);
        RuleFor(m => m.SeoTitle).MaximumLength(70);
        RuleFor(m => m.SeoDescription).MaximumLength(170);
        RuleFor(m => m.DisplayOrder).InclusiveBetween(0, 999);
        RuleForEach(m => m.Features).ChildRules(f =>
        {
            f.RuleFor(x => x.Title).NotEmpty().WithMessage("Every feature needs a title.").MaximumLength(80);
            f.RuleFor(x => x.Description).MaximumLength(300);
        });
        RuleForEach(m => m.Modules).ChildRules(f => f.RuleFor(x => x.Name).NotEmpty().WithMessage("Every module needs a name.").MaximumLength(80));
        RuleForEach(m => m.PricingTiers).ChildRules(f =>
        {
            f.RuleFor(x => x.Name).NotEmpty().WithMessage("Every pricing tier needs a name.").MaximumLength(60);
            f.RuleFor(x => x.MonthlyPriceKes).GreaterThanOrEqualTo(0).When(x => x.MonthlyPriceKes.HasValue);
        });
        RuleFor(m => m.Images.Count).LessThanOrEqualTo(Product.MaxImages).WithMessage($"Use at most {Product.MaxImages} images.");
        RuleForEach(m => m.Images).ChildRules(i =>
        {
            i.RuleFor(x => x.Alt).NotEmpty().WithMessage("Every image needs a short description (alt text) for screen readers.").MaximumLength(200);
            i.RuleFor(x => x.Caption).MaximumLength(200);
        });
        RuleFor(m => m.PricingDisplay).IsInEnum();
        RuleFor(m => m.LiveDemoUrl)
            .Must(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            .When(m => !string.IsNullOrWhiteSpace(m.LiveDemoUrl))
            .WithMessage("The live demo link must be a full https:// address.")
            .MaximumLength(300);
        RuleFor(m => m.LiveDemoNote).MaximumLength(200);
        RuleForEach(m => m.Faqs).ChildRules(f =>
        {
            f.RuleFor(x => x.Question).NotEmpty().WithMessage("Every FAQ needs a question.").MaximumLength(200);
            f.RuleFor(x => x.Answer).NotEmpty().WithMessage("Every FAQ needs an answer.").MaximumLength(1000);
        });
    }
}

public sealed class SaveProduct(
    IDbContextFactory<ApplicationDBContext> contextFactory,
    IValidator<ProductEditorModel> validator,
    TimeProvider clock,
    ContentHistory history)
{
    public async Task<ProductEditorModel?> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var p = await db.Products.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

        return p is null ? null : new ProductEditorModel
        {
            Id = p.Id,
            Version = p.Version,
            Slug = p.Slug,
            Name = p.Name,
            Tagline = p.Tagline,
            Summary = p.Summary,
            ProblemStatement = p.ProblemStatement,
            Audience = p.Audience,
            AccentColor = p.AccentColor,
            Status = p.Status,
            Publication = p.Publication,
            DisplayOrder = p.DisplayOrder,
            DemoKey = p.DemoKey,
            TrialEnabled = p.TrialEnabled,
            SeoTitle = p.SeoTitle,
            SeoDescription = p.SeoDescription,
            Features = [.. p.Features.Select(f => new ProductEditorModel.FeatureRow { Title = f.Title, Description = f.Description, Icon = f.Icon })],
            Modules = [.. p.Modules.Select(m => new ProductEditorModel.ModuleRow { Name = m.Name, Description = m.Description, Status = m.Status })],
            PricingTiers = [.. p.PricingTiers.Select(t => new ProductEditorModel.PricingRow
            {
                Name = t.Name,
                MonthlyPriceKes = t.MonthlyPriceKes,
                Unit = t.Unit,
                Description = t.Description,
                Includes = string.Join('\n', t.Includes),
                Highlighted = t.Highlighted
            })],
            Faqs = [.. p.Faqs.Select(f => new ProductEditorModel.FaqRow { Question = f.Question, Answer = f.Answer })],
            Images = [.. p.Images.Select(i => new ProductEditorModel.ImageRow { MediaId = i.MediaId, Url = i.Url, Alt = i.Alt, Caption = i.Caption, IsHero = i.IsHero })],
            PricingDisplay = p.PricingDisplay,
            LiveDemoUrl = p.LiveDemoUrl,
            LiveDemoNote = p.LiveDemoNote
        };
    }

    /// <summary>An earlier version, ready to be saved over the current one (the slug never changes).</summary>
    public async Task<ProductEditorModel?> LoadRevisionAsync(Guid id, int number, CancellationToken cancellationToken)
    {
        var current = await LoadAsync(id, cancellationToken);
        var old = await history.LoadAsync<ProductEditorModel>(ContentTypes.Product, id, number, cancellationToken);
        if (current is null || old is null)
        {
            return null;
        }

        old.Id = id;
        old.Version = current.Version;
        old.Slug = current.Slug;
        return old;
    }

    public async Task<AppResponse<ProductEditorModel>> HandleAsync(ProductEditorModel model, CancellationToken cancellationToken, string? actor = null, string? note = null)
    {
        var validation = await validator.ValidateAsync(model, cancellationToken);
        if (!validation.IsValid)
        {
            return AppResponses.Failure<ProductEditorModel>(new("product.invalid", validation.Errors[0].ErrorMessage));
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = clock.GetUtcNow();
        Product product;

        if (model.Id is { } id)
        {
            var existing = await db.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (existing is null)
            {
                return AppResponses.Failure<ProductEditorModel>(new("product.not_found", "This product no longer exists."));
            }

            // Optimistic concurrency: the save only succeeds if nobody else changed the product since it was loaded.
            db.Entry(existing).Property(p => p.Version).OriginalValue = model.Version;
            product = existing;
        }
        else
        {
            if (await db.Products.AnyAsync(p => p.Slug == model.Slug, cancellationToken))
            {
                return AppResponses.Failure<ProductEditorModel>(new("product.slug_taken", "Another product already uses that slug."));
            }

            product = Product.Create(
                model.Slug,
                model.Name,
                model.Tagline,
                model.Summary,
                model.ProblemStatement,
                model.Audience,
                model.AccentColor,
                string.Empty,
                model.Status,
                model.DisplayOrder,
                model.DemoKey,
                model.TrialEnabled,
                now);
            db.Products.Add(product);
        }

        product.UpdateDetails(
            model.Name,
            model.Tagline,
            model.Summary,
            model.ProblemStatement,
            model.Audience,
            model.AccentColor,
            model.Status,
            model.DisplayOrder,
            model.DemoKey,
            model.TrialEnabled,
            model.SeoTitle,
            model.SeoDescription,
            model.Publication,
            now);

        product.SetContent(
            model.Features.Select(f => new ProductFeature(f.Title.Trim(), f.Description.Trim(), f.Icon.Trim())),
            model.Modules.Select(m => new ProductModule(m.Name.Trim(), m.Description.Trim(), m.Status)),
            model.PricingTiers.Select(t => new PricingTier(
                t.Name.Trim(),
                t.MonthlyPriceKes,
                t.Unit.Trim(),
                t.Description.Trim(),
                [.. t.Includes.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
                t.Highlighted)),
            model.Faqs.Select(f => new ProductFaq(f.Question.Trim(), f.Answer.Trim())));
        product.SetImages(model.Images.Select(i => new ProductImage(i.MediaId, i.Url, i.Alt.Trim(), string.IsNullOrWhiteSpace(i.Caption) ? null : i.Caption.Trim(), i.IsHero)));
        product.SetPricingDisplay(model.PricingDisplay);
        product.SetLiveDemo(model.LiveDemoUrl, model.LiveDemoNote);

        // The product's images are attached in this same transaction; ones removed in the editor are released.
        if (!await MediaUploads.SyncAsync(db, MediaOwners.Product, product.Id, [.. model.Images.Select(i => i.MediaId)], now, cancellationToken))
        {
            return AppResponses.Failure<ProductEditorModel>(new("product.media", "One of the images is no longer available. Upload it again."));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AppResponses.Failure<ProductEditorModel>(new(
                "product.conflict",
                "Someone else saved this product while you were editing. Reload to see their changes, then reapply yours."));
        }

        var saved = await LoadAsync(product.Id, cancellationToken);
        await history.RecordAsync(ContentTypes.Product, product.Id, saved!, saved!.Name, note ?? saved.Publication.ToString(), actor ?? "system", cancellationToken);
        return AppResponses.Success(saved!, "Saved.");
    }
}
