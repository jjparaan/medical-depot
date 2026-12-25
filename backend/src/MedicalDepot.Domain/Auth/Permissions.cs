namespace MedicalDepot.Domain.Auth;

/// <param name="SuperAdminOnly">
/// Reserved for the SuperAdmin role: it cannot be granted to any other role, and a stored grant of it to another role is ignored.
/// </param>
/// <param name="OwnerOrAbove">
/// Reserved for the Owner and SuperAdmin roles: it cannot be granted to Staff, Investor or a custom role, and a stored grant of it
/// to one of those is ignored.
/// </param>
public sealed record PermissionDefinition(
    string Key, string Label, string Description, bool SuperAdminOnly = false, bool OwnerOrAbove = false);

/// <summary>
/// The permission registry. A permission is a module: it grants the module's screens and its API (read and write).
/// The order here is the order everywhere (menus, the Roles matrix, <c>permissions</c> in /api/auth/me).
/// </summary>
public static class Permissions
{
    public const string Dashboard = "dashboard";
    public const string Products = "products";
    public const string Purchasing = "purchasing";
    public const string Inquiries = "inquiries";
    public const string RecordSales = "record_sales";
    public const string Sales = "sales";
    public const string Reports = "reports";
    public const string Users = "users";
    public const string SystemConfig = "system_config";
    public const string Roles = "roles";
    public const string Audit = "audit";

    public static readonly IReadOnlyList<PermissionDefinition> All =
    [
        new(Dashboard, "Dashboard", "Stock and inquiry summary figures."),
        new(Products, "Products", "Products, categories and stock movements."),
        new(Purchasing, "Purchasing", "Suppliers, purchase orders and receiving stock."),
        new(Inquiries, "Inquiries", "Customer inquiries and their status."),
        new(RecordSales, "Record sales", "Record sales that did not come from an inquiry, see the sales list and count the cash at the end of the day."),
        new(Sales, "Sales", "Void sales, correct how a sale was paid, see revenue and profit, and see earlier days on the Sales page and earlier cash counts."),
        new(Reports, "Reports", "Inquiry demand and stock reports."),
        new(Users, "Users", "Staff and investor accounts.", OwnerOrAbove: true),
        new(SystemConfig, "System Config", "System settings that tune the shop.", SuperAdminOnly: true),
        new(Roles, "Roles", "Which modules each role can open.", SuperAdminOnly: true),
        new(Audit, "Audit log", "Who did what, and when."),
    ];

    public static bool IsKnown(string key) => All.Any(p => p.Key == key);

    /// <summary>True for a module only the SuperAdmin role may hold (System Config, Roles).</summary>
    public static bool IsSuperAdminOnly(string key) => All.Any(p => p.Key == key && p.SuperAdminOnly);

    /// <summary>
    /// Whether a stored grant of the module to the role counts. A SuperAdmin-only module is never granted to a stored role,
    /// and an Owner-or-above module (Users) only to the Owner role. SuperAdmin is not stored: it holds every module in code.
    /// </summary>
    public static bool IsGrantable(string key, string role) =>
        All.FirstOrDefault(p => p.Key == key) is { } p && !p.SuperAdminOnly && (!p.OwnerOrAbove || role == Auth.Roles.Owner);
}
