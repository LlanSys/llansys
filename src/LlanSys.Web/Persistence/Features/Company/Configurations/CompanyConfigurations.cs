using LlanSys.Web.Domain.Features.Company;
using LlanSys.Web.Domain.Features.Legal;
using LlanSys.Web.Domain.Features.Proof;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LlanSys.Web.Persistence.Features.Company.Configurations;

internal sealed class CompanyDetailsConfiguration : IEntityTypeConfiguration<CompanyDetails>
{
    public void Configure(EntityTypeBuilder<CompanyDetails> builder)
    {
        builder.ToTable("company_details");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.LegalName).HasMaxLength(150);
        builder.Property(c => c.TradingName).HasMaxLength(150);
        builder.Property(c => c.RegistrationNumber).HasMaxLength(60);
        builder.Property(c => c.Address).HasMaxLength(400);
        builder.Property(c => c.Phone).HasMaxLength(40);
        builder.Property(c => c.Email).HasMaxLength(254);
        builder.Property(c => c.OfficeHours).HasMaxLength(200);
        builder.Property(c => c.MapLink).HasMaxLength(500);
        builder.Property(c => c.SocialLinks).HasColumnType("jsonb");
        builder.Property(c => c.Version).IsRowVersion();
    }
}

internal sealed class CompanyProfileConfiguration : IEntityTypeConfiguration<CompanyProfile>
{
    public void Configure(EntityTypeBuilder<CompanyProfile> builder)
    {
        builder.ToTable("company_profile");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.StoryHtml).HasMaxLength(60_000);
        builder.Property(c => c.Mission).HasMaxLength(600);
        builder.Property(c => c.Vision).HasMaxLength(600);
        builder.Property(c => c.Values).HasColumnType("jsonb");
        builder.Property(c => c.Version).IsRowVersion();
    }
}

internal sealed class TeamMemberConfiguration : IEntityTypeConfiguration<TeamMember>
{
    public void Configure(EntityTypeBuilder<TeamMember> builder)
    {
        builder.ToTable("team_members");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Name).HasMaxLength(120);
        builder.Property(t => t.Role).HasMaxLength(120);
        builder.Property(t => t.Bio).HasMaxLength(1000);
        builder.Property(t => t.PhotoUrl).HasMaxLength(250);
        builder.Property(t => t.Version).IsRowVersion();
    }
}

internal sealed class LegalDocumentConfiguration : IEntityTypeConfiguration<LegalDocument>
{
    public void Configure(EntityTypeBuilder<LegalDocument> builder)
    {
        builder.ToTable("legal_documents");
        builder.HasKey(d => d.Id);
        builder.HasIndex(d => d.Kind).IsUnique();
        builder.Property(d => d.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.DraftHtml).HasMaxLength(60_000);
        builder.Property(d => d.DraftUpdatedBy).HasMaxLength(254);
        builder.Property(d => d.Version).IsRowVersion();
        builder.Ignore(d => d.Current);
        builder.HasMany(d => d.Revisions).WithOne().HasForeignKey(r => r.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(d => d.Revisions).HasField("revisions").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LegalRevisionConfiguration : IEntityTypeConfiguration<LegalRevision>
{
    public void Configure(EntityTypeBuilder<LegalRevision> builder)
    {
        builder.ToTable("legal_revisions");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasIndex(r => new { r.DocumentId, r.Number }).IsUnique();
        builder.Property(r => r.Html).HasMaxLength(60_000);
        builder.Property(r => r.ChangeSummary).HasMaxLength(500);
        builder.Property(r => r.PublishedBy).HasMaxLength(254);
    }
}

internal sealed class TestimonialConfiguration : IEntityTypeConfiguration<Testimonial>
{
    public void Configure(EntityTypeBuilder<Testimonial> builder)
    {
        builder.ToTable("testimonials");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Quote).HasMaxLength(800);
        builder.Property(t => t.PersonName).HasMaxLength(120);
        builder.Property(t => t.PersonRole).HasMaxLength(120);
        builder.Property(t => t.Organisation).HasMaxLength(150);
        builder.Property(t => t.ProductSlug).HasMaxLength(80);
        builder.Property(t => t.LogoUrl).HasMaxLength(250);
        builder.Property(t => t.Consent).HasColumnType("jsonb");
        builder.Property(t => t.Version).IsRowVersion();
    }
}

internal sealed class CaseStudyConfiguration : IEntityTypeConfiguration<CaseStudy>
{
    public void Configure(EntityTypeBuilder<CaseStudy> builder)
    {
        builder.ToTable("case_studies");
        builder.HasKey(c => c.Id);
        builder.HasIndex(c => c.Slug).IsUnique();
        builder.Property(c => c.Slug).HasMaxLength(80);
        builder.Property(c => c.Title).HasMaxLength(160);
        builder.Property(c => c.Organisation).HasMaxLength(150);
        builder.Property(c => c.ProductSlug).HasMaxLength(80);
        builder.Property(c => c.Summary).HasMaxLength(600);
        builder.Property(c => c.ChallengeHtml).HasMaxLength(60_000);
        builder.Property(c => c.SolutionHtml).HasMaxLength(60_000);
        builder.Property(c => c.ResultsHtml).HasMaxLength(60_000);
        builder.Property(c => c.Images).HasColumnType("jsonb");
        builder.Property(c => c.Consent).HasColumnType("jsonb");
        builder.Property(c => c.Version).IsRowVersion();
    }
}

internal sealed class LegalAcceptanceConfiguration : IEntityTypeConfiguration<LegalAcceptance>
{
    public void Configure(EntityTypeBuilder<LegalAcceptance> builder)
    {
        builder.ToTable("legal_acceptances");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Email).HasMaxLength(254);
        builder.Property(a => a.Context).HasMaxLength(40);
        builder.Property(a => a.IpAddress).HasMaxLength(45);
        builder.HasIndex(a => a.Email);
        builder.HasIndex(a => a.ReferenceId);
    }
}
