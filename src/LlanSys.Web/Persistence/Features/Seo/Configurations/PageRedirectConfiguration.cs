using LlanSys.Web.Domain.Features.Seo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Seo.Configurations;

internal sealed class PageRedirectConfiguration : IEntityTypeConfiguration<PageRedirect>
{
    public void Configure(EntityTypeBuilder<PageRedirect> builder)
    {
        builder.ToTable("page_redirects");
        builder.HasKey(r => r.Id);
        builder.HasIndex(r => r.FromPath).IsUnique();
        builder.Property(r => r.FromPath).HasMaxLength(300);
        builder.Property(r => r.ToPath).HasMaxLength(300);
    }
}
