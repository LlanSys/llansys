using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Infrastructure.Features.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Persistence.DataContext;

public sealed class ApplicationDBContext(DbContextOptions<ApplicationDBContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<TrialRequest> TrialRequests => Set<TrialRequest>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDBContext).Assembly);
    }
}
