using LlanSys.Tests.Integration.Infrastructure;
using LlanSys.Web.Application.Features.Products.Admin.SaveProduct;
using LlanSys.Web.Application.Features.Retention;
using LlanSys.Web.Application.Features.Trials.Admin.TransitionTrial;
using LlanSys.Web.Application.Features.Trials.Public.RequestTrial;
using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LlanSys.Tests.Integration.Application;

/// <summary>The application operations against a real PostgreSQL database.</summary>
[Collection(WebTestGroup.Name)]
public sealed class OperationTests(LlanSysWebFactory factory)
{
    [Fact]
    public async Task ValidTrialRequestIsSaved()
    {
        var company = $"Saved College {Guid.NewGuid():N}";

        var response = await RequestTrialAsync(new RequestTrialRequest
        {
            ProductSlug = "llaned",
            CompanyName = company,
            ContactName = "Jane",
            ContactEmail = "Jane@Example.Test",
            AcceptTerms = true
        });

        Assert.True(response.IsSuccess);
        var saved = await FindTrialAsync(company);
        Assert.NotNull(saved);
        Assert.Equal(TrialStatus.Requested, saved.Status);
        Assert.Equal(TrialSource.Trial, saved.Source);
        Assert.Equal("jane@example.test", saved.ContactEmail);
        Assert.Equal(2, await CountAcceptancesAsync(saved.Id));
    }

    [Fact]
    public async Task HoneypotSubmissionsLookSuccessfulButAreNotSaved()
    {
        var company = $"Bot Ltd {Guid.NewGuid():N}";

        var response = await RequestTrialAsync(new RequestTrialRequest
        {
            ProductSlug = "llaned",
            CompanyName = company,
            ContactName = "Bot",
            ContactEmail = "bot@example.test",
            AcceptTerms = true,
            Website = "http://spam.example"
        });

        Assert.True(response.IsSuccess);
        Assert.Null(await FindTrialAsync(company));
    }

    [Fact]
    public async Task ComingSoonProductsBecomeSalesRequests()
    {
        var company = $"Clinic {Guid.NewGuid():N}";

        var response = await RequestTrialAsync(new RequestTrialRequest
        {
            ProductSlug = "llanhealth",
            CompanyName = company,
            ContactName = "Dr Test",
            ContactEmail = "dr@example.test",
            AcceptTerms = true,
            Source = TrialSource.Trial
        });

        Assert.True(response.IsSuccess);
        Assert.Equal(TrialSource.Sales, (await FindTrialAsync(company))!.Source);
    }

    [Fact]
    public async Task InvalidRequestIsRejectedOnTheServer()
    {
        var response = await RequestTrialAsync(new RequestTrialRequest { ProductSlug = "llaned", ContactEmail = "nope" });

        Assert.False(response.IsSuccess);
        Assert.Equal("trial.invalid", response.Error!.Code);
    }

    [Fact]
    public async Task SecondEditorSavingAStaleProductGetsAConflict()
    {
        var id = await factory.WithScopeAsync(async sp =>
            await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContext()
                .Products
                .Where(p => p.Slug == "llanassure")
                .Select(p => p.Id)
                .SingleAsync());

        var first = await LoadAsync(id);
        var second = await LoadAsync(id);

        first.Tagline = "First editor's tagline";
        var firstSave = await SaveAsync(first);
        Assert.True(firstSave.IsSuccess);

        second.Tagline = "Second editor's tagline";
        var secondSave = await SaveAsync(second);

        Assert.False(secondSave.IsSuccess);
        Assert.Equal("product.conflict", secondSave.Error!.Code);
        Assert.Equal("First editor's tagline", (await LoadAsync(id)).Tagline);
    }

    [Fact]
    public async Task TrialPipelineRejectsSkippedSteps()
    {
        var company = $"Pipeline Co {Guid.NewGuid():N}";
        await RequestTrialAsync(new RequestTrialRequest
        {
            ProductSlug = "llanpos",
            CompanyName = company,
            ContactName = "Owner",
            ContactEmail = "owner@example.test",
            AcceptTerms = true
        });
        var trial = (await FindTrialAsync(company))!;

        var skipped = await TransitionAsync(new TransitionTrialRequest(trial.Id, trial.Version, TrialStatus.Converted));
        var valid = await TransitionAsync(new TransitionTrialRequest(trial.Id, trial.Version, TrialStatus.Qualified));

        Assert.Equal("trial.invalid_transition", skipped.Error!.Code);
        Assert.True(valid.IsSuccess);
        Assert.Equal("sales@llansys.test", (await FindTrialAsync(company))!.StatusChangedBy);
    }

    [Fact]
    public async Task RetentionDeletesOldRejectedTrialsButKeepsAcceptances()
    {
        var company = $"Retention Co {Guid.NewGuid():N}";
        await RequestTrialAsync(new RequestTrialRequest
        {
            ProductSlug = "llanpos",
            CompanyName = company,
            ContactName = "Owner",
            ContactEmail = "owner@example.test",
            AcceptTerms = true
        });
        var trial = (await FindTrialAsync(company))!;
        Assert.True((await TransitionAsync(new TransitionTrialRequest(trial.Id, trial.Version, TrialStatus.Rejected))).IsSuccess);

        await factory.WithScopeAsync(async sp =>
        {
            var cleanup = new RetentionCleanup(
                sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>(),
                Options.Create(new RetentionSettings { TrialDays = 90, LeadMonths = 24 }),
                new ShiftedClock(TimeSpan.FromDays(91)));
            return await cleanup.RunAsync(CancellationToken.None);
        });

        Assert.Null(await FindTrialAsync(company));
        Assert.Equal(2, await CountAcceptancesAsync(trial.Id));
    }

    private sealed class ShiftedClock(TimeSpan offset) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return base.GetUtcNow() + offset;
        }
    }

    private Task<Web.SharedKernel.Responses.AppResponse<RequestTrialResult>> RequestTrialAsync(RequestTrialRequest request)
    {
        request.FormToken ??= factory.AgedFormToken();
        return factory.WithScopeAsync(sp => sp.GetRequiredService<RequestTrial>().HandleAsync(request, null, null, CancellationToken.None));
    }

    private Task<Web.SharedKernel.Responses.AppResponse<TrialStatus>> TransitionAsync(TransitionTrialRequest request)
    {
        return factory.WithScopeAsync(sp => sp.GetRequiredService<TransitionTrial>().HandleAsync(request, "sales@llansys.test", CancellationToken.None));
    }

    private Task<ProductEditorModel> LoadAsync(Guid id)
    {
        return factory.WithScopeAsync(async sp => (await sp.GetRequiredService<SaveProduct>().LoadAsync(id, CancellationToken.None))!);
    }

    private Task<Web.SharedKernel.Responses.AppResponse<ProductEditorModel>> SaveAsync(ProductEditorModel model)
    {
        return factory.WithScopeAsync(sp => sp.GetRequiredService<SaveProduct>().HandleAsync(model, CancellationToken.None));
    }

    private Task<TrialRequest?> FindTrialAsync(string company)
    {
        return factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            return await db.TrialRequests.AsNoTracking().SingleOrDefaultAsync(t => t.CompanyName == company);
        });
    }

    private Task<int> CountAcceptancesAsync(Guid trialId)
    {
        return factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            return await db.LegalAcceptances.CountAsync(a => a.ReferenceId == trialId);
        });
    }
}
