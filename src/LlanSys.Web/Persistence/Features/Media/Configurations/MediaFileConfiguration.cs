using LlanSys.Web.Domain.Features.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Media.Configurations;

internal sealed class MediaFileConfiguration : IEntityTypeConfiguration<MediaFile>
{
    public void Configure(EntityTypeBuilder<MediaFile> builder)
    {
        builder.ToTable("media_files");
        builder.HasKey(m => m.Id);
        builder.HasIndex(m => m.Key).IsUnique();
        builder.HasIndex(m => new { m.OwnerType, m.OwnerId });
        builder.HasIndex(m => m.ReleasedAt);
        builder.Property(m => m.Key).HasMaxLength(200);
        builder.Property(m => m.ContentType).HasMaxLength(60);
        builder.Property(m => m.OwnerType).HasMaxLength(40);
        builder.Property(m => m.UploadedBy).HasMaxLength(254);
        builder.Ignore(m => m.Url);
        builder.Ignore(m => m.IsPending);
    }
}
