using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LlanSys.Web.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

        var dataSource = new NpgsqlDataSourceBuilder(connectionString)
            .EnableDynamicJson()
            .Build();

        services.AddSingleton(dataSource);
        services.AddDbContextFactory<ApplicationDBContext>(options => options.UseNpgsql(dataSource));
        services.AddScoped<ProductCatalogueSeeder>();
        services.AddHealthChecks().AddDbContextCheck<ApplicationDBContext>(tags: ["ready"]);

        return services;
    }

    /// <summary>Seeds catalogue content when <c>Seed:ProductCatalogue</c> is true. Migrations are applied separately.</summary>
    public static async Task SeedProductCatalogueAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Seed:ProductCatalogue"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ProductCatalogueSeeder>().SeedAsync(CancellationToken.None);
    }
}
