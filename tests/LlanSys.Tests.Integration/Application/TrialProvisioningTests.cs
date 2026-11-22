using System.Net;
using System.Text;
using System.Text.Json;
using LlanSys.Tests.Integration.Infrastructure;
using LlanSys.Web.Application.Features.Products.Admin.SaveProduct;
using LlanSys.Web.Application.Features.Trials.Admin.ProvisionTrial;
using LlanSys.Web.Application.Features.Trials.Admin.TransitionTrial;
using LlanSys.Web.Application.Features.Trials.Common;
using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Infrastructure.Features.Trials;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace LlanSys.Tests.Integration.Application;

/// <summary>Phase 8: trial accounts (Manual and Api per product), customer emails, reminders, expiry, live demos.</summary>
[Collection(WebTestGroup.Name)]
public sealed class TrialProvisioningTests(LlanSysWebFactory factory)
{
    private const string Staff = "sales@llansys.test";

    [Fact]
    public async Task ManualProvisioningRecordsTheSignInLinkAndEmailsTheCustomer()
    {
        var (id, email) = await QualifiedTrialAsync("llaned");
        var provision = ActivatorUtilities.CreateInstance<ProvisionTrial>(factory.Services);

        // Unsafe links are refused, and a status button can no longer skip provisioning.
        Assert.False((await provision.ManualAsync(new(id, await VersionAsync(id), "http://evil.example/login", 14, null), Staff, CancellationToken.None)).IsSuccess);
        Assert.False((await ActivatorUtilities.CreateInstance<TransitionTrial>(factory.Services)
            .HandleAsync(new(id, await VersionAsync(id), TrialStatus.Provisioned), Staff, CancellationToken.None)).IsSuccess);

        var result = await provision.ManualAsync(new(id, await VersionAsync(id), "https://school.llaned.example/welcome", 14, "tenant-42"), Staff, CancellationToken.None);
        Assert.True(result.IsSuccess, result.Message);

        var trial = await TrialAsync(id);
        Assert.Equal(TrialStatus.Provisioned, trial.Status);
        Assert.Equal("tenant-42", trial.ExternalReference);
        Assert.InRange(trial.TrialEndsAt!.Value, DateTimeOffset.UtcNow.AddDays(13.9), DateTimeOffset.UtcNow.AddDays(14.1));

        var mail = await LatestEmailAsync(email);
        Assert.Equal("trial.ready", mail.Kind);
        Assert.Contains("https://school.llaned.example/welcome", mail.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApiProvisioningSignsTheRequestAndUsesTheReturnedAccount()
    {
        var (id, email) = await QualifiedTrialAsync("llanpay");
        using var handler = new RecordingHandler(HttpStatusCode.Created, """{"accessUrl":"https://acme.llanpay.example/setup","reference":"acc_123"}""");
        using var http = new HttpClient(handler, disposeHandler: false);
        var provision = ApiProvision(http);

        var result = await provision.ViaApiAsync(id, await VersionAsync(id), Staff, CancellationToken.None);
        Assert.True(result.IsSuccess, result.Message);

        // The product can verify the request came from this site, and retries reuse the same idempotency key.
        var sent = handler.Requests.Single();
        var timestamp = sent.Headers.GetValues(ApiTrialProvisioner.TimestampHeader).Single();
        Assert.Equal("sha256=" + ApiTrialProvisioner.Sign(Secret, timestamp, sent.Body), sent.Headers.GetValues(ApiTrialProvisioner.SignatureHeader).Single());
        Assert.Equal(id.ToString(), sent.Headers.GetValues(ApiTrialProvisioner.IdempotencyHeader).Single());
        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal("llanpay", body.RootElement.GetProperty("product").GetString());
        Assert.Equal(email, body.RootElement.GetProperty("contactEmail").GetString());

        var trial = await TrialAsync(id);
        Assert.Equal(TrialStatus.Provisioned, trial.Status);
        Assert.Equal("acc_123", trial.ExternalReference);
        Assert.Contains("https://acme.llanpay.example/setup", (await LatestEmailAsync(email)).HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailedApiProvisioningKeepsTheRequestQualifiedAndShowsTheError()
    {
        var (id, email) = await QualifiedTrialAsync("llanpay");
        using var handler = new RecordingHandler(HttpStatusCode.Conflict, """{"error":"Organisation already exists"}""");
        using var http = new HttpClient(handler, disposeHandler: false);
        var provision = ApiProvision(http);

        var result = await provision.ViaApiAsync(id, await VersionAsync(id), Staff, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("Organisation already exists", result.Message, StringComparison.Ordinal);
        var trial = await TrialAsync(id);
        Assert.Equal(TrialStatus.Qualified, trial.Status);
        Assert.Equal(1, trial.ProvisioningAttempts);
        Assert.NotNull(trial.ProvisioningError);
        Assert.Equal(0, await CountEmailsAsync(email, "trial.ready"));
    }

    [Fact]
    public async Task CustomersAreRemindedBeforeTheEndAndTrialsExpireOnTime()
    {
        var (id, email) = await QualifiedTrialAsync("llaned");
        var provision = ActivatorUtilities.CreateInstance<ProvisionTrial>(factory.Services);
        Assert.True((await provision.ManualAsync(new(id, await VersionAsync(id), "https://t.llaned.example", 5, null), Staff, CancellationToken.None)).IsSuccess);

        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow.AddDays(3));
        await Lifecycle(clock).RunAsync(CancellationToken.None);
        Assert.Equal("trial.ending", (await LatestEmailAsync(email)).Kind);

        // Running again the same day does not send a second reminder.
        await Lifecycle(clock).RunAsync(CancellationToken.None);
        Assert.Equal(1, await CountEmailsAsync(email, "trial.ending"));

        clock.Advance(TimeSpan.FromDays(3));
        await Lifecycle(clock).RunAsync(CancellationToken.None);
        Assert.Equal(TrialStatus.Expired, (await TrialAsync(id)).Status);
        Assert.Equal("trial.ended", (await LatestEmailAsync(email)).Kind);
    }

    [Fact]
    public void ApiProductsWithoutAnHttpsEndpointOrStrongSecretAreRefusedAtStartup()
    {
        var settings = new TrialSettings();
        settings.Products["llaned"] = new()
        {
            Mode = "Api",
            Endpoint = "https://llaned.example/provision",
            Secret = "short"
        };
        Assert.False(TrialServiceCollectionExtensions.Validate(settings));

        settings.Products["llaned"] = new()
        {
            Mode = "Api",
            Endpoint = "http://llaned.example/provision",
            Secret = Secret
        };
        Assert.False(TrialServiceCollectionExtensions.Validate(settings));

        settings.Products["llaned"] = new()
        {
            Mode = "Api",
            Endpoint = "https://llaned.example/provision",
            Secret = Secret
        };
        Assert.True(TrialServiceCollectionExtensions.Validate(settings));
    }

    [Fact]
    public async Task LiveDemoLinkIsShownOnTheProductPageAndMustBeHttps()
    {
        await using var db = await Db();
        var id = await db.Products.Where(p => p.Slug == "llanpos").Select(p => p.Id).SingleAsync();
        var save = ActivatorUtilities.CreateInstance<SaveProduct>(factory.Services);

        var model = (await save.LoadAsync(id, CancellationToken.None))!;
        model.LiveDemoUrl = "http://demo.llanpos.example";
        Assert.False((await save.HandleAsync(model, CancellationToken.None)).IsSuccess);

        model.LiveDemoUrl = "https://demo.llanpos.example";
        model.LiveDemoNote = "Sign in with demo / demo";
        Assert.True((await save.HandleAsync(model, CancellationToken.None)).IsSuccess);

        var page = await factory.CreateBrowserClient().GetStringAsync("/products/llanpos");
        Assert.Contains("href=\"https://demo.llanpos.example\"", page, StringComparison.Ordinal);
        Assert.Contains("Sign in with demo / demo", page, StringComparison.Ordinal);

        model = (await save.LoadAsync(id, CancellationToken.None))!;
        model.LiveDemoUrl = null;
        Assert.True((await save.HandleAsync(model, CancellationToken.None)).IsSuccess);
    }

    private const string Secret = "integration-test-secret-0123456789abcdef";

    private ProvisionTrial ApiProvision(HttpClient http)
    {
        var settings = new TrialSettings();
        settings.Products["llanpay"] = new()
        {
            Mode = "Api",
            Endpoint = "https://provision.llanpay.example/trials",
            Secret = Secret
        };
        var options = Options.Create(settings);
        var client = new ApiTrialProvisioner(http, options, TimeProvider.System, NullLogger<ApiTrialProvisioner>.Instance);
        return ActivatorUtilities.CreateInstance<ProvisionTrial>(factory.Services, (ITrialProvisioner)client, options);
    }

    private TrialLifecycle Lifecycle(TimeProvider clock)
    {
        return ActivatorUtilities.CreateInstance<TrialLifecycle>(factory.Services, clock);
    }

    private async Task<(Guid Id, string Email)> QualifiedTrialAsync(string productSlug)
    {
        await using var db = await Db();
        var productId = await db.Products.Where(p => p.Slug == productSlug).Select(p => p.Id).SingleAsync();
        var email = $"trial-{Guid.NewGuid():N}@customer.test";
        var trial = TrialRequest.Submit(productId, "Acme Academy", "Jane Doe", email, null, OrganisationSize.Small, TrialSource.Trial, null, DateTimeOffset.UtcNow);
        Assert.True(trial.TransitionTo(TrialStatus.Qualified, Staff, DateTimeOffset.UtcNow));
        db.TrialRequests.Add(trial);
        await db.SaveChangesAsync();
        return (trial.Id, email);
    }

    private async Task<uint> VersionAsync(Guid id)
    {
        return (await TrialAsync(id)).Version;
    }

    private async Task<TrialRequest> TrialAsync(Guid id)
    {
        await using var db = await Db();
        return await db.TrialRequests.AsNoTracking().SingleAsync(t => t.Id == id);
    }

    private async Task<Web.Domain.Features.Notifications.OutboxEmail> LatestEmailAsync(string email)
    {
        await using var db = await Db();
        return await db.OutboxEmails.AsNoTracking().Where(e => e.ToAddress == email).OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id).FirstAsync();
    }

    private async Task<int> CountEmailsAsync(string email, string kind)
    {
        await using var db = await Db();
        return await db.OutboxEmails.CountAsync(e => e.ToAddress == email && e.Kind == kind);
    }

    private Task<ApplicationDBContext> Db()
    {
        return factory.Services.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
    }

    private sealed class RecordingHandler(HttpStatusCode status, string responseBody) : HttpMessageHandler
    {
        public List<(System.Net.Http.Headers.HttpRequestHeaders Headers, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.Headers, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(status) { Content = new StringContent(responseBody, Encoding.UTF8, "application/json") };
        }
    }
}
