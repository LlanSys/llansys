using System.Net.Mail;
using LlanSys.Web.Application.Features.Media.Common;
using LlanSys.Web.Domain.Features.Company;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using LlanSys.Web.SharedKernel.RichText;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Web.Application.Features.Company.Admin.EditCompany;

public sealed class CompanyDetailsModel
{
    public uint Version
    {
        get; set;
    }

    public string? LegalName
    {
        get; set;
    }

    public string? TradingName
    {
        get; set;
    }

    public string? RegistrationNumber
    {
        get; set;
    }

    public string? Address
    {
        get; set;
    }

    public string? Phone
    {
        get; set;
    }

    public string? Email
    {
        get; set;
    }

    public string? OfficeHours
    {
        get; set;
    }

    public string? MapLink
    {
        get; set;
    }

    public Dictionary<string, string> SocialLinks { get; set; } = [];
}

public sealed class CompanyProfileModel
{
    public uint Version
    {
        get; set;
    }

    public string? StoryHtml
    {
        get; set;
    }

    public string? Mission
    {
        get; set;
    }

    public string? Vision
    {
        get; set;
    }

    public List<ValueRow> Values { get; set; } = [];

    public sealed class ValueRow
    {
        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;
    }
}

public sealed class TeamMemberModel
{
    public Guid? Id
    {
        get; set;
    }

    public uint Version
    {
        get; set;
    }

    public string Name { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string? Bio
    {
        get; set;
    }

    public Guid? PhotoMediaId
    {
        get; set;
    }

    public string? PhotoUrl
    {
        get; set;
    }

    public int DisplayOrder
    {
        get; set;
    }

    public bool IsPublished
    {
        get; set;
    }
}

/// <summary>Company details, the About page text and the team. Empty values are allowed: the site shows "Coming soon".</summary>
public sealed class EditCompany(IDbContextFactory<ApplicationDBContext> contextFactory, TimeProvider clock)
{
    private const string Conflict = "Someone else saved this while you were editing. Reload to see their changes.";

    public async Task<CompanyDetailsModel> LoadDetailsAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var d = await db.CompanyDetails.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return d is null ? new CompanyDetailsModel() : new CompanyDetailsModel
        {
            Version = d.Version,
            LegalName = d.LegalName,
            TradingName = d.TradingName,
            RegistrationNumber = d.RegistrationNumber,
            Address = d.Address,
            Phone = d.Phone,
            Email = d.Email,
            OfficeHours = d.OfficeHours,
            MapLink = d.MapLink,
            SocialLinks = new Dictionary<string, string>(d.SocialLinks)
        };
    }

    public async Task<AppResponse<bool>> SaveDetailsAsync(CompanyDetailsModel model, CancellationToken cancellationToken)
    {
        if (Clean(model.Email) is { } email && !MailAddress.TryCreate(email, out _))
        {
            return Fail("company.email", "Enter a valid email address.");
        }

        var links = model.SocialLinks.Where(l => CompanyDetails.SocialNetworks.Contains(l.Key) && !string.IsNullOrWhiteSpace(l.Value))
            .ToDictionary(l => l.Key, l => l.Value.Trim());
        if (links.Values.Append(Clean(model.MapLink)).OfType<string>().Any(url => !IsHttpsUrl(url)))
        {
            return Fail("company.links", "Links must be full https:// addresses.");
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var details = await db.CompanyDetails.SingleOrDefaultAsync(cancellationToken);
        if (details is null)
        {
            details = new CompanyDetails();
            db.CompanyDetails.Add(details);
        }
        else
        {
            db.Entry(details).Property(d => d.Version).OriginalValue = model.Version;
        }

        details.LegalName = Clean(model.LegalName, 150);
        details.TradingName = Clean(model.TradingName, 150);
        details.RegistrationNumber = Clean(model.RegistrationNumber, 60);
        details.Address = Clean(model.Address, 400);
        details.Phone = Clean(model.Phone, 40);
        details.Email = Clean(model.Email, 254);
        details.OfficeHours = Clean(model.OfficeHours, 200);
        details.MapLink = Clean(model.MapLink, 500);
        details.SocialLinks = links;
        details.UpdatedAt = clock.GetUtcNow();
        return await SaveAsync(db, cancellationToken);
    }

    public async Task<CompanyProfileModel> LoadProfileAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var p = await db.CompanyProfiles.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return p is null ? new CompanyProfileModel() : new CompanyProfileModel
        {
            Version = p.Version,
            StoryHtml = p.StoryHtml,
            Mission = p.Mission,
            Vision = p.Vision,
            Values = [.. p.Values.Select(v => new CompanyProfileModel.ValueRow { Title = v.Title, Description = v.Description })]
        };
    }

    public async Task<AppResponse<bool>> SaveProfileAsync(CompanyProfileModel model, CancellationToken cancellationToken)
    {
        if ((model.StoryHtml?.Length ?? 0) > RichTextSanitizer.MaxLength)
        {
            return Fail("company.story", "The story is too long.");
        }

        if (model.Values.Any(v => string.IsNullOrWhiteSpace(v.Title)) || model.Values.Count > 12)
        {
            return Fail("company.values", "Every value needs a title (up to 12 values).");
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var profile = await db.CompanyProfiles.SingleOrDefaultAsync(cancellationToken);
        if (profile is null)
        {
            profile = new CompanyProfile();
            db.CompanyProfiles.Add(profile);
        }
        else
        {
            db.Entry(profile).Property(p => p.Version).OriginalValue = model.Version;
        }

        var story = RichTextSanitizer.Sanitize(model.StoryHtml);
        profile.StoryHtml = story.Length == 0 ? null : story;
        profile.Mission = Clean(model.Mission, 600);
        profile.Vision = Clean(model.Vision, 600);
        profile.Values = [.. model.Values.Select(v => new CompanyValue(v.Title.Trim(), (v.Description ?? string.Empty).Trim()))];
        profile.UpdatedAt = clock.GetUtcNow();
        return await SaveAsync(db, cancellationToken);
    }

    public async Task<IReadOnlyList<TeamMemberModel>> ListTeamAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.TeamMembers.AsNoTracking().OrderBy(t => t.DisplayOrder).ThenBy(t => t.Name)
            .Select(t => new TeamMemberModel
            {
                Id = t.Id,
                Version = t.Version,
                Name = t.Name,
                Role = t.Role,
                Bio = t.Bio,
                PhotoMediaId = t.PhotoMediaId,
                PhotoUrl = t.PhotoUrl,
                DisplayOrder = t.DisplayOrder,
                IsPublished = t.IsPublished
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<AppResponse<bool>> SaveTeamMemberAsync(TeamMemberModel model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.Name) || string.IsNullOrWhiteSpace(model.Role) || model.Name.Length > 120 || model.Role.Length > 120)
        {
            return Fail("team.invalid", "Enter a name and role (up to 120 characters each).");
        }

        if ((model.Bio?.Length ?? 0) > 1000)
        {
            return Fail("team.bio", "Keep the bio under 1,000 characters.");
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        TeamMember member;
        if (model.Id is { } id)
        {
            var existing = await db.TeamMembers.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (existing is null)
            {
                return Fail("team.not_found", "This person was removed by someone else.");
            }

            db.Entry(existing).Property(t => t.Version).OriginalValue = model.Version;
            member = existing;
        }
        else
        {
            member = TeamMember.Create();
            db.TeamMembers.Add(member);
        }

        member.Name = model.Name.Trim();
        member.Role = model.Role.Trim();
        member.Bio = Clean(model.Bio, 1000);
        member.PhotoMediaId = model.PhotoMediaId;
        member.PhotoUrl = model.PhotoMediaId is null ? null : model.PhotoUrl;
        member.DisplayOrder = model.DisplayOrder;
        member.IsPublished = model.IsPublished;

        if (!await MediaUploads.SyncAsync(db, MediaOwners.TeamMember, member.Id, model.PhotoMediaId is { } photo ? [photo] : [], clock.GetUtcNow(), cancellationToken))
        {
            return Fail("team.media", "The photo is no longer available. Upload it again.");
        }

        return await SaveAsync(db, cancellationToken);
    }

    public async Task<AppResponse<bool>> DeleteTeamMemberAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var member = await db.TeamMembers.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (member is null)
        {
            return AppResponses.Success(true, "Already removed.");
        }

        db.TeamMembers.Remove(member);
        await MediaUploads.ReleaseAllAsync(db, MediaOwners.TeamMember, id, clock.GetUtcNow(), cancellationToken);
        return await SaveAsync(db, cancellationToken);
    }

    private static async Task<AppResponse<bool>> SaveAsync(ApplicationDBContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return AppResponses.Success(true, "Saved.");
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail("content.conflict", Conflict);
        }
    }

    internal static bool IsHttpsUrl(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
    }

    private static string? Clean(string? value, int max = int.MaxValue)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > max ? trimmed[..max] : trimmed;
    }

    private static AppResponse<bool> Fail(string code, string message)
    {
        return AppResponses.Failure<bool>(new(code, message));
    }
}
