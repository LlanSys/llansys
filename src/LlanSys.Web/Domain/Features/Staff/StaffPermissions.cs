namespace LlanSys.Web.Domain.Features.Staff;

/// <summary>
/// Everything a staff member can be allowed to do. Permissions are granted to roles (stored as role claims of type
/// <see cref="ClaimType"/>); a user gets the union of their roles' permissions.
/// </summary>
public static class StaffPermissions
{
    public const string ClaimType = "permission";

    public const string ProductsEdit = "products.edit";
    public const string ContentEdit = "content.edit";
    public const string BlogWrite = "blog.write";
    public const string LeadsManage = "leads.manage";
    public const string TrialsManage = "trials.manage";
    public const string EmailManage = "email.manage";
    public const string StaffView = "staff.view";
    public const string StaffManage = "staff.manage";
    public const string RolesManage = "roles.manage";

    public static IReadOnlyList<PermissionInfo> All
    {
        get;
    } =
    [
        new(ProductsEdit, "Content", "Edit products, pricing, FAQs and screenshots"),
        new(ContentEdit, "Content", "Edit company details, About page, team, legal pages, industries, testimonials and case studies"),
        new(BlogWrite, "Content", "Write, publish and delete blog posts"),
        new(LeadsManage, "Leads", "Work the inbox (enquiries, support, partners, demos, privacy requests)"),
        new(TrialsManage, "Leads", "Work trial requests"),
        new(EmailManage, "Leads", "See email delivery and retry failed emails"),
        new(StaffView, "Staff", "See staff accounts and the change history"),
        new(StaffManage, "Staff", "Invite, deactivate and change staff accounts"),
        new(RolesManage, "Staff", "Create roles and change what they allow")
    ];

    public static bool IsKnown(string permission)
    {
        return All.Any(p => p.Key == permission);
    }
}

public sealed record PermissionInfo(string Key, string Group, string Description);

/// <summary>Roles created at startup. Admin always holds every permission and cannot be edited or deleted.</summary>
public static class BuiltInRoles
{
    public const string Admin = "Admin";
    public const string Editor = "Editor";
    public const string Sales = "Sales";

    public static IReadOnlyDictionary<string, string[]> DefaultPermissions
    {
        get;
    } = new Dictionary<string, string[]>
    {
        [Admin] = [.. StaffPermissions.All.Select(p => p.Key)],
        [Editor] = [StaffPermissions.ProductsEdit, StaffPermissions.ContentEdit, StaffPermissions.BlogWrite],
        [Sales] = [StaffPermissions.LeadsManage, StaffPermissions.TrialsManage, StaffPermissions.EmailManage]
    };

    public static bool IsBuiltIn(string role)
    {
        return DefaultPermissions.ContainsKey(role);
    }
}
