using LlanSys.Web.Domain.Features.Staff;
using Microsoft.AspNetCore.Identity;

namespace LlanSys.Web.Infrastructure.Features.Identity;

public sealed class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>False once deactivated. Deactivated accounts are also locked out and their sessions revoked.</summary>
    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt
    {
        get; set;
    }

    public DateTimeOffset? DeactivatedAt
    {
        get; set;
    }

    public string? DeactivationReason
    {
        get; set;
    }

    /// <summary>True until the invited person sets a password.</summary>
    public bool InvitationPending
    {
        get; set;
    }
}

/// <summary>Kept for existing callers; the built-in role names now live in <see cref="BuiltInRoles"/>.</summary>
public static class StaffRoles
{
    public const string Admin = BuiltInRoles.Admin;
    public const string Editor = BuiltInRoles.Editor;
    public const string Sales = BuiltInRoles.Sales;

    public static readonly string[] All = [Admin, Editor, Sales];
}

/// <summary>Authorization policy names. Each one requires the matching permission claim (see StaffPermissions).</summary>
public static class StaffPolicies
{
    /// <summary>Any signed-in staff member with at least one permission.</summary>
    public const string Staff = "Staff";

    public const string ManageContent = StaffPermissions.ProductsEdit;
    public const string EditContent = StaffPermissions.ContentEdit;
    public const string WriteBlog = StaffPermissions.BlogWrite;
    public const string ManageLeads = StaffPermissions.LeadsManage;
    public const string ManageTrials = StaffPermissions.TrialsManage;
    public const string ManageEmail = StaffPermissions.EmailManage;
    public const string ViewStaff = StaffPermissions.StaffView;
    public const string ManageStaff = StaffPermissions.StaffManage;
    public const string ManageRoles = StaffPermissions.RolesManage;
}
