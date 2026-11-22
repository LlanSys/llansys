using LlanSys.Web.Domain.Features.Blog;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Domain.Features.Industries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Content.Configurations;

internal sealed class BlogPostConfiguration : IEntityTypeConfiguration<BlogPost>
{
    public void Configure(EntityTypeBuilder<BlogPost> builder)
    {
        builder.ToTable("blog_posts");
        builder.HasKey(p => p.Id);
        builder.HasIndex(p => p.Slug).IsUnique();
        builder.HasIndex(p => new { p.IsPublished, p.PublishedAt });
        builder.Property(p => p.Slug).HasMaxLength(80);
        builder.Property(p => p.Title).HasMaxLength(160);
        builder.Property(p => p.Summary).HasMaxLength(300);
        builder.Property(p => p.BodyHtml).HasMaxLength(60_000);
        builder.Property(p => p.AuthorName).HasMaxLength(120);
        builder.Property(p => p.ProductSlug).HasMaxLength(80);

        // text[] so tag filters translate to SQL (array containment).
        builder.Property(p => p.Tags).HasColumnType("text[]");
        builder.Property(p => p.Images).HasColumnType("jsonb");
        builder.Property(p => p.Version).IsRowVersion();
    }
}

internal sealed class IndustryConfiguration : IEntityTypeConfiguration<Industry>
{
    public void Configure(EntityTypeBuilder<Industry> builder)
    {
        builder.ToTable("industries");
        builder.HasKey(i => i.Id);
        builder.HasIndex(i => i.Slug).IsUnique();
        builder.Property(i => i.Slug).HasMaxLength(80);
        builder.Property(i => i.Name).HasMaxLength(80);
        builder.Property(i => i.Summary).HasMaxLength(300);
        builder.Property(i => i.ChallengesHtml).HasMaxLength(60_000);
        builder.Property(i => i.HowWeHelpHtml).HasMaxLength(60_000);
        builder.Property(i => i.ProductSlugs).HasColumnType("text[]");
        builder.Property(i => i.Images).HasColumnType("jsonb");
        builder.Property(i => i.Version).IsRowVersion();
    }
}

internal sealed class ContentRevisionConfiguration : IEntityTypeConfiguration<ContentRevision>
{
    public void Configure(EntityTypeBuilder<ContentRevision> builder)
    {
        builder.ToTable("content_revisions");
        builder.HasKey(r => r.Id);
        builder.HasIndex(r => new { r.ContentType, r.ContentId, r.Number }).IsUnique();
        builder.Property(r => r.ContentType).HasMaxLength(40);
        builder.Property(r => r.Snapshot).HasColumnType("jsonb");
        builder.Property(r => r.Label).HasMaxLength(200);
        builder.Property(r => r.Note).HasMaxLength(200);
        builder.Property(r => r.SavedBy).HasMaxLength(256);
    }
}
