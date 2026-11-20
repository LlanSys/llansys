using LlanSys.Web.Domain.Features.Company;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Company.Public.GetCompany;

public sealed record PublicCompanyDetails(
    string? LegalName,
    string? TradingName,
    string? RegistrationNumber,
    string? Address,
    string? Phone,
    string? Email,
    string? OfficeHours,
    string? MapLink,
    IReadOnlyDictionary<string, string> SocialLinks)
{
    public static readonly PublicCompanyDetails Empty = new(null, null, null, null, null, null, null, null, new Dictionary<string, string>());

    public bool HasContact => Phone is not null || Email is not null || Address is not null;
}

public sealed record PublicTeamMember(string Name, string Role, string? Bio, string? PhotoUrl);

public sealed class GetCompany(IDbContextFactory<ApplicationDBContext> contextFactory)
{
    public async Task<PublicCompanyDetails> DetailsAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var d = await db.CompanyDetails.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return d is null
            ? PublicCompanyDetails.Empty
            : new PublicCompanyDetails(d.LegalName, d.TradingName, d.RegistrationNumber, d.Address, d.Phone, d.Email, d.OfficeHours, d.MapLink, d.SocialLinks);
    }

    public async Task<CompanyProfile?> ProfileAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.CompanyProfiles.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PublicTeamMember>> TeamAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.TeamMembers.AsNoTracking().Where(t => t.IsPublished).OrderBy(t => t.DisplayOrder).ThenBy(t => t.Name)
            .Select(t => new PublicTeamMember(t.Name, t.Role, t.Bio, t.PhotoUrl))
            .ToListAsync(cancellationToken);
    }
}
