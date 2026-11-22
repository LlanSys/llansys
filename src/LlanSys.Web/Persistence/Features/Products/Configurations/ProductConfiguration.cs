using LlanSys.Web.Domain.Features.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Products.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");
        builder.HasKey(p => p.Id);
        builder.HasIndex(p => p.Slug).IsUnique();
        builder.Property(p => p.Slug).HasMaxLength(80);
        builder.Property(p => p.Name).HasMaxLength(80);
        builder.Property(p => p.Tagline).HasMaxLength(160);
        builder.Property(p => p.Summary).HasMaxLength(600);
        builder.Property(p => p.ProblemStatement).HasMaxLength(1200);
        builder.Property(p => p.Audience).HasMaxLength(300);
        builder.Property(p => p.AccentColor).HasMaxLength(9);
        builder.Property(p => p.Icon).HasMaxLength(40);
        builder.Property(p => p.DemoKey).HasMaxLength(40);
        builder.Property(p => p.SeoTitle).HasMaxLength(70);
        builder.Property(p => p.SeoDescription).HasMaxLength(170);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Publication).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.LiveDemoUrl).HasMaxLength(300);
        builder.Property(p => p.LiveDemoNote).HasMaxLength(200);
        builder.Property(p => p.Version).IsRowVersion();

        builder.Property(p => p.Features).HasColumnType("jsonb");
        builder.Property(p => p.Modules).HasColumnType("jsonb");
        builder.Property(p => p.PricingTiers).HasColumnType("jsonb");
        builder.Property(p => p.Faqs).HasColumnType("jsonb");
        builder.Property(p => p.Images).HasColumnType("jsonb");
        builder.Property(p => p.PricingDisplay).HasConversion<string>().HasMaxLength(24);
    }
}
