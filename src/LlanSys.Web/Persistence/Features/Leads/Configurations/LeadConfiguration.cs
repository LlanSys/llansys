using LlanSys.Web.Domain.Features.Leads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Leads.Configurations;

internal sealed class LeadConfiguration : IEntityTypeConfiguration<Lead>
{
    public void Configure(EntityTypeBuilder<Lead> builder)
    {
        builder.ToTable("leads");
        builder.HasKey(l => l.Id);
        builder.HasIndex(l => l.Reference).IsUnique();
        builder.HasIndex(l => new { l.Status, l.ReceivedAt });
        builder.HasIndex(l => l.Email);

        builder.Property(l => l.Reference).HasMaxLength(20);
        builder.Property(l => l.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(l => l.Outcome).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Name).HasMaxLength(120);
        builder.Property(l => l.Email).HasMaxLength(254);
        builder.Property(l => l.Phone).HasMaxLength(30);
        builder.Property(l => l.Organisation).HasMaxLength(150);
        builder.Property(l => l.ProductSlug).HasMaxLength(80);
        builder.Property(l => l.Subject).HasMaxLength(200);
        builder.Property(l => l.Message).HasMaxLength(4000);
        builder.Property(l => l.Details).HasColumnType("jsonb");
        builder.Property(l => l.SourceIpHash).HasMaxLength(64);
        builder.Property(l => l.AssignedTo).HasMaxLength(254);
        builder.Property(l => l.Version).IsRowVersion();

        builder.HasMany(l => l.Activities)
            .WithOne()
            .HasForeignKey(a => a.LeadId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(l => l.Activities).HasField("activities").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
