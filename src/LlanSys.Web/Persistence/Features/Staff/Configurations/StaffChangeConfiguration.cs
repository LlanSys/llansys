using LlanSys.Web.Domain.Features.Staff;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Staff.Configurations;

internal sealed class StaffChangeConfiguration : IEntityTypeConfiguration<StaffChange>
{
    public void Configure(EntityTypeBuilder<StaffChange> builder)
    {
        builder.ToTable("staff_changes");
        builder.HasKey(c => c.Id);
        builder.HasIndex(c => c.At);
        builder.HasIndex(c => c.Target);
        builder.Property(c => c.Actor).HasMaxLength(254);
        builder.Property(c => c.Target).HasMaxLength(254);
        builder.Property(c => c.Action).HasMaxLength(120);
        builder.Property(c => c.Detail).HasMaxLength(1000);
    }
}
