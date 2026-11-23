using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using LlanSys.Web.SharedKernel.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

namespace LlanSys.Tests.Integration.Infrastructure;

/// <summary>
/// Runs the real app in memory against a throwaway PostgreSQL container with all migrations applied and the
/// product catalogue seeded. One instance is shared by every test class in the "web" collection.
/// </summary>
public sealed class LlanSysWebFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@llansys.test";
    public const string StaffInbox = "team@llansys.test";

    /// <summary>Uploaded files for this test run; deleted afterwards.</summary>
    public static readonly string MediaFolder = Path.Combine(Path.GetTempPath(), "llansys-tests-media-" + Guid.NewGuid().ToString("N"));

    // Same major version as the compose stack and production (ADR-0001).
    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("llansys_tests")
        .Build();

    public async Task InitializeAsync()
    {
        await database.StartAsync();

        // Applied exactly as a deployment would: migrations first, then the app starts.
        var options = new DbContextOptionsBuilder<ApplicationDBContext>().UseNpgsql(database.GetConnectionString()).Options;
        await using (var context = new ApplicationDBContext(options))
        {
            await context.Database.MigrateAsync();
        }

        // Program reads these while building the host, so they are set before the first client is created.
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", database.GetConnectionString());
        Environment.SetEnvironmentVariable("Seed__ProductCatalogue", "true");
        Environment.SetEnvironmentVariable("BootstrapAdmin__Email", AdminEmail);
        Environment.SetEnvironmentVariable("BootstrapAdmin__Password", "Integration-Test-Password-1");

        // Tests drive the outbox themselves (no background worker) and inspect what was queued.
        Environment.SetEnvironmentVariable("Email__WorkerEnabled", "false");
        Environment.SetEnvironmentVariable("Media__LocalPath", MediaFolder);
        Environment.SetEnvironmentVariable("Media__CleanupEnabled", "false");
        Environment.SetEnvironmentVariable("Retention__WorkerEnabled", "false");
        Environment.SetEnvironmentVariable("DataProtection__Store", "Database");
        Environment.SetEnvironmentVariable("Email__StaffNotificationAddress", StaffInbox);
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await database.DisposeAsync();
        if (Directory.Exists(MediaFolder))
        {
            Directory.Delete(MediaFolder, recursive: true);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);

            // Requests carrying X-Test-User are authenticated as that real user; everything else (challenge,
            // forbid, sign-in pages) still goes through the app's own cookie scheme.
            services.PostConfigure<AuthenticationOptions>(o => o.DefaultAuthenticateScheme = TestAuthHandler.SchemeName);
        });
    }

    public HttpClient CreateBrowserClient()
    {
        return CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public HttpClient CreateClientAs(string email)
    {
        var client = CreateBrowserClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, email);
        return client;
    }

    /// <summary>Creates (or returns) a staff user with the given role and two-factor state.</summary>
    public async Task<ApplicationUser> EnsureStaffAsync(string email, string role, bool twoFactorEnabled)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, DisplayName = email };
            Check(await users.CreateAsync(user, "Integration-Test-Password-1"));
            Check(await users.AddToRoleAsync(user, role));
        }

        Check(await users.SetTwoFactorEnabledAsync(user, twoFactorEnabled));
        return user;
    }

    public async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    /// <summary>A form-guard token issued a minute ago, as if a person had just filled the form in.</summary>
    public string AgedFormToken()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow.AddMinutes(-1));
        return new FormGuard(Services.GetRequiredService<IDataProtectionProvider>(), clock, Services.GetRequiredService<IConfiguration>()).IssueToken();
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }
}

[CollectionDefinition(Name)]
public sealed class WebTestGroup : ICollectionFixture<LlanSysWebFactory>
{
    public const string Name = "web";
}
