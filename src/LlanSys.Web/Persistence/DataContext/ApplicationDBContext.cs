using LlanSys.Web.Domain.Features.Blog;
using LlanSys.Web.Domain.Features.Company;
using LlanSys.Web.Domain.Features.Content;
using LlanSys.Web.Domain.Features.Industries;
using LlanSys.Web.Domain.Features.Leads;
using LlanSys.Web.Domain.Features.Legal;
using LlanSys.Web.Domain.Features.Media;
using LlanSys.Web.Domain.Features.Notifications;
using LlanSys.Web.Domain.Features.Products;
using LlanSys.Web.Domain.Features.Proof;
using LlanSys.Web.Domain.Features.Seo;
using LlanSys.Web.Domain.Features.Staff;
using LlanSys.Web.Domain.Features.Trials;
using LlanSys.Web.Infrastructure.Features.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Persistence.DataContext;

public sealed class ApplicationDBContext(DbContextOptions<ApplicationDBContext> options) : IdentityDbContext<ApplicationUser>(options), IDataProtectionKeyContext
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<TrialRequest> TrialRequests => Set<TrialRequest>();

    public DbSet<Lead> Leads => Set<Lead>();

    public DbSet<OutboxEmail> OutboxEmails => Set<OutboxEmail>();

    public DbSet<StaffChange> StaffChanges => Set<StaffChange>();

    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();

    public DbSet<CompanyDetails> CompanyDetails => Set<CompanyDetails>();

    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();

    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();

    public DbSet<LegalDocument> LegalDocuments => Set<LegalDocument>();

    public DbSet<LegalAcceptance> LegalAcceptances => Set<LegalAcceptance>();

    public DbSet<Testimonial> Testimonials => Set<Testimonial>();

    public DbSet<CaseStudy> CaseStudies => Set<CaseStudy>();

    public DbSet<PageRedirect> PageRedirects => Set<PageRedirect>();

    public DbSet<BlogPost> BlogPosts => Set<BlogPost>();

    public DbSet<Industry> Industries => Set<Industry>();

    public DbSet<ContentRevision> ContentRevisions => Set<ContentRevision>();

    /// <summary>ASP.NET Core data protection keys (cookies, antiforgery, form tokens) when DataProtection:Store is Database.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDBContext).Assembly);
    }
}
