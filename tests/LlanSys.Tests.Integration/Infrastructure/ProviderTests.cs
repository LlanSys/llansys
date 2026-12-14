using LlanSys.Web.Application.Features.Media.Common;
using LlanSys.Web.Application.Features.Notifications.Common;
using LlanSys.Web.Infrastructure.Features.Email;
using LlanSys.Web.Infrastructure.Features.Media;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Testcontainers.Azurite;
using DotNet.Testcontainers.Builders;

namespace LlanSys.Tests.Integration.Infrastructure;

/// <summary>
/// Each provider is chosen by configuration alone. Storage providers run against real emulators
/// (Azurite for Azure Blob, Adobe S3Mock for S3 / Hetzner Object Storage); email providers are checked for wiring and
/// startup validation (sending needs real accounts).
/// </summary>
[Collection(WebTestGroup.Name)]
public sealed class ProviderTests(LlanSysWebFactory factory)
{
    [Theory]
    [InlineData("Smtp", typeof(SmtpEmailSender))]
    [InlineData("Resend", typeof(ResendEmailSender))]
    [InlineData("SendGrid", typeof(SendGridEmailSender))]
    [InlineData("Brevo", typeof(BrevoEmailSender))]
    [InlineData("AzureCommunication", typeof(AzureCommunicationEmailSender))]
    [InlineData("AmazonSes", typeof(AmazonSesEmailSender))]
    [InlineData("NoOp", typeof(NoOpEmailSender))]
    public void EmailProviderIsPickedByConfiguration(string provider, Type expected)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Email:Provider"] = provider,
            ["Email:FromAddress"] = "noreply@llansys.test",
            ["Email:StaffNotificationAddress"] = "team@llansys.test",
            ["Email:Smtp:Host"] = "smtp.llansys.test",
            ["Email:Resend:ApiKey"] = "re_test",
            ["Email:SendGrid:ApiKey"] = "SG.test",
            ["Email:Brevo:ApiKey"] = "xkeysib-test",
            ["Email:AzureCommunication:ConnectionString"] = "endpoint=https://acs-llansys.communication.azure.com/;accesskey=dGVzdA==",
            ["Email:AmazonSes:Region"] = "eu-west-1"
        };
        using var services = Build(settings, s => s.AddEmail(Configuration(s), new FakeEnvironment()));

        using var scope = services.CreateScope();
        Assert.IsType(expected, scope.ServiceProvider.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public void AzureCommunicationWithoutAConnectionStringIsRefusedAtStartup()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Email:Provider"] = "AzureCommunication",
            ["Email:FromAddress"] = "noreply@llansys.test",
            ["Email:StaffNotificationAddress"] = "team@llansys.test"
        };
        using var services = Build(settings, s => s.AddEmail(Configuration(s), new FakeEnvironment()));

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<EmailSettings>>().Value);
        Assert.Contains("AzureCommunication:ConnectionString", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("mars-north-1")]
    public void AmazonSesWithoutAValidRegionIsRefusedAtStartup(string? region)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Email:Provider"] = "AmazonSes",
            ["Email:FromAddress"] = "noreply@llansys.test",
            ["Email:StaffNotificationAddress"] = "team@llansys.test",
            ["Email:AmazonSes:Region"] = region
        };
        using var services = Build(settings, s => s.AddEmail(Configuration(s), new FakeEnvironment()));

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<EmailSettings>>().Value);
        Assert.Contains("AmazonSes:Region", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AwsS3WithoutKeysUsesTheHostRoleButCompatibleStoresStillNeedKeys()
    {
        var aws = new Dictionary<string, string?> { ["Media:Provider"] = "S3", ["Media:S3:Bucket"] = "llansys-media", ["Media:S3:Region"] = "eu-west-1" };
        using (var services = Build(aws, s => s.AddMedia(Configuration(s))))
        {
            Assert.True(services.GetRequiredService<IOptions<MediaSettings>>().Value.S3.UsesAmbientCredentials);
            Assert.IsType<S3MediaStorage>(services.GetRequiredService<IMediaStorage>());
        }

        var compatible = new Dictionary<string, string?>(aws) { ["Media:S3:ServiceUrl"] = "https://s3.example.test" };
        using (var services = Build(compatible, s => s.AddMedia(Configuration(s))))
        {
            Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<MediaSettings>>().Value);
        }
    }

    [Fact]
    public void HetznerObjectStorageNeedsAValidLocation()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Media:Provider"] = "HetznerObjectStorage",
            ["Media:Hetzner:Location"] = "mars1",
            ["Media:Hetzner:Bucket"] = "b",
            ["Media:Hetzner:AccessKey"] = "a",
            ["Media:Hetzner:SecretKey"] = "s"
        };
        using var services = Build(settings, s => s.AddMedia(Configuration(s)));

        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<MediaSettings>>().Value);
    }

    [Fact]
    public void HetznerPresetPointsAtHetznersEndpoint()
    {
        var s3 = new MediaSettings.HetznerSettings { Location = "nbg1", Bucket = "llansys-media", AccessKey = "a", SecretKey = "s" }.ToS3();

        Assert.Equal("https://nbg1.your-objectstorage.com", s3.ServiceUrl);
        Assert.Equal("nbg1", s3.Region);
        Assert.Equal("llansys-media", s3.Bucket);
    }

    [Fact]
    public async Task AzureBlobStorageSavesReadsAndDeletes()
    {
        await using var azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.35.0").WithCommand("--skipApiVersionCheck").Build();
        await azurite.StartAsync();
        var connection = azurite.GetConnectionString();
        await new Azure.Storage.Blobs.BlobContainerClient(connection, "media").CreateIfNotExistsAsync();

        var settings = new Dictionary<string, string?>
        {
            ["Media:Provider"] = "AzureBlob",
            ["Media:AzureBlob:ConnectionString"] = connection,
            ["Media:AzureBlob:Container"] = "media"
        };
        await RoundTripAsync(settings, typeof(AzureBlobMediaStorage));
    }

    [Fact]
    public async Task S3CompatibleStorageSavesReadsAndDeletes()
    {
        await using var s3mock = new ContainerBuilder("adobe/s3mock:4.7.0")
            .WithPortBinding(9090, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(9090).ForPath("/")))
            .Build();
        await s3mock.StartAsync();
        var serviceUrl = $"http://{s3mock.Hostname}:{s3mock.GetMappedPublicPort(9090)}";
        using (var admin = new Amazon.S3.AmazonS3Client(
            new Amazon.Runtime.BasicAWSCredentials("test", "test"),
            new Amazon.S3.AmazonS3Config { ServiceURL = serviceUrl, ForcePathStyle = true, AuthenticationRegion = "us-east-1" }))
        {
            await admin.PutBucketAsync("llansys-media");
        }

        var settings = new Dictionary<string, string?>
        {
            ["Media:Provider"] = "S3",
            ["Media:S3:ServiceUrl"] = serviceUrl,
            ["Media:S3:Bucket"] = "llansys-media",
            ["Media:S3:AccessKey"] = "test",
            ["Media:S3:SecretKey"] = "test",
            ["Media:S3:Prefix"] = "test/"
        };
        await RoundTripAsync(settings, typeof(S3MediaStorage));
    }

    [Fact]
    public void ForwardedHeadersAreOnlyTrustedFromConfiguredProxies()
    {
        var options = new ForwardedHeadersOptions();
        ReverseProxySettings.Apply(options, new ReverseProxySettings { Enabled = true, KnownNetworks = ["172.16.0.0/12"] });

        Assert.Single(options.KnownIPNetworks);
        Assert.Equal(1, options.ForwardLimit);

        var trustAll = new ForwardedHeadersOptions();
        ReverseProxySettings.Apply(trustAll, new ReverseProxySettings { Enabled = true, TrustAllProxies = true });
        Assert.Equal(2, trustAll.KnownIPNetworks.Count);
    }

    [Fact]
    public async Task DataProtectionKeysAreStoredInTheDatabase()
    {
        // Rendering a page with a form creates an antiforgery token, which needs a key.
        await factory.CreateBrowserClient().GetAsync("/contact");

        var keys = await factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            return await db.DataProtectionKeys.CountAsync();
        });
        Assert.True(keys > 0);
    }

    private static async Task RoundTripAsync(Dictionary<string, string?> settings, Type expected)
    {
        using var services = Build(
            settings,
            s =>
            {
                s.AddSingleton<IHostEnvironment>(new FakeEnvironment());
                s.AddMedia(Configuration(s));
            });

        var storage = services.GetRequiredService<IMediaStorage>();
        Assert.IsType(expected, storage);

        var key = $"2026/11/{Guid.NewGuid():N}.webp";
        await storage.SaveAsync(key, new MemoryStream([1, 2, 3, 4]), "image/webp", CancellationToken.None);

        await using (var read = await storage.OpenAsync(key, CancellationToken.None))
        {
            Assert.NotNull(read);
            using var copy = new MemoryStream();
            await read.CopyToAsync(copy);
            Assert.Equal([1, 2, 3, 4], copy.ToArray());
        }

        await storage.DeleteAsync(key, CancellationToken.None);
        Assert.Null(await storage.OpenAsync(key, CancellationToken.None));
    }

    private static ServiceProvider Build(Dictionary<string, string?> settings, Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddDbContextFactory<ApplicationDBContext>(o => o.UseNpgsql("Host=unused"));
        register(services);
        return services.BuildServiceProvider();
    }

    private static IConfiguration Configuration(IServiceCollection services)
    {
        return (IConfiguration)services.Single(d => d.ServiceType == typeof(IConfiguration)).ImplementationInstance!;
    }

    private sealed class FakeEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";

        public string ApplicationName { get; set; } = "LlanSys.Web";

        public string ContentRootPath { get; set; } = Path.GetTempPath();

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
