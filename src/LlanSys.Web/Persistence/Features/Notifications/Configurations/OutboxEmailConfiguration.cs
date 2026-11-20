using LlanSys.Web.Domain.Features.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Notifications.Configurations;

internal sealed class OutboxEmailConfiguration : IEntityTypeConfiguration<OutboxEmail>
{
    public void Configure(EntityTypeBuilder<OutboxEmail> builder)
    {
        builder.ToTable("outbox_emails");
        builder.HasKey(e => e.Id);

        // The worker's query: due, unsent emails in order.
        builder.HasIndex(e => new { e.Status, e.NextAttemptAt });

        builder.Property(e => e.Kind).HasMaxLength(60);
        builder.Property(e => e.ToAddress).HasMaxLength(254);
        builder.Property(e => e.ToName).HasMaxLength(120);
        builder.Property(e => e.Subject).HasMaxLength(250);
        builder.Property(e => e.ReplyTo).HasMaxLength(254);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.LastError).HasMaxLength(1000);
        builder.Property(e => e.Provider).HasMaxLength(30);
        builder.Property(e => e.Version).IsRowVersion();
    }
}
