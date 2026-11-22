using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Features.Trials;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Trials.Configurations;

internal sealed class TrialRequestConfiguration : IEntityTypeConfiguration<TrialRequest>
{
    public void Configure(EntityTypeBuilder<TrialRequest> builder)
    {
        builder.ToTable("trial_requests");
        builder.HasKey(t => t.Id);
        builder.HasOne<Product>().WithMany().HasForeignKey(t => t.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(t => new { t.Status, t.RequestedAt });
        builder.Property(t => t.CompanyName).HasMaxLength(150);
        builder.Property(t => t.ContactName).HasMaxLength(120);
        builder.Property(t => t.ContactEmail).HasMaxLength(254);
        builder.Property(t => t.ContactPhone).HasMaxLength(30);
        builder.Property(t => t.Notes).HasMaxLength(1000);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.OrganisationSize).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.StatusChangedBy).HasMaxLength(254);
        builder.Property(t => t.AccessUrl).HasMaxLength(500);
        builder.Property(t => t.ExternalReference).HasMaxLength(120);
        builder.Property(t => t.ProvisioningError).HasMaxLength(500);
        builder.HasIndex(t => new { t.Status, t.TrialEndsAt });
        builder.Property(t => t.Version).IsRowVersion();
    }
}
