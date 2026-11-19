using Microsoft.AspNetCore.Identity;

namespace LlanSys.Web.Infrastructure.Features.Identity;

public sealed class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;
}

public static class StaffRoles
{
    public const string Admin = "Admin";
    public const string Editor = "Editor";
    public const string Sales = "Sales";

    public static readonly string[] All = [Admin, Editor, Sales];
}

public static class StaffPolicies
{
    /// <summary>Any signed-in staff member.</summary>
    public const string Staff = "Staff";

    /// <summary>Can edit public content (products).</summary>
    public const string ManageContent = "ManageContent";

    /// <summary>Can work trial requests and leads.</summary>
    public const string ManageLeads = "ManageLeads";
}
