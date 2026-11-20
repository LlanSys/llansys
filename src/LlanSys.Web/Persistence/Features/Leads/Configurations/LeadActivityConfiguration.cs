using LlanSys.Web.Domain.Features.Leads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Leads.Configurations;

internal sealed class LeadActivityConfiguration : IEntityTypeConfiguration<LeadActivity>
{
    public void Configure(EntityTypeBuilder<LeadActivity> builder)
    {
        builder.ToTable("lead_activities");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasIndex(a => new { a.LeadId, a.At });
        builder.Property(a => a.Actor).HasMaxLength(254);
        builder.Property(a => a.Action).HasMaxLength(120);
        builder.Property(a => a.Note).HasMaxLength(2000);
    }
}
