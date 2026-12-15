namespace MedicalDepot.Domain.Auth;

/// <param name="SuperAdminOnly">
/// Reserved for the SuperAdmin role: it cannot be granted to any other role, and a stored grant of it to another role is ignored.
/// </param>
public sealed record PermissionDefinition(string Key, string Label, string Description, bool SuperAdminOnly = false);

/// <summary>
/// The permission registry. A permission is a module: it grants the module's screens and its API (read and write).
/// The order here is the order everywhere (menus, the Roles matrix, <c>permissions</c> in /api/auth/me).
/// </summary>
public static class Permissions
{
    public const string Dashboard = "dashboard";
    public const string Products = "products";
    public const string Inquiries = "inquiries";
    public const string Sales = "sales";
    public const string Reports = "reports";
    public const string Users = "users";
    public const string SystemConfig = "system_config";
    public const string Roles = "roles";

    public static readonly IReadOnlyList<PermissionDefinition> All =
    [
        new(Dashboard, "Dashboard", "Stock and inquiry summary figures."),
        new(Products, "Products", "Products, categories and stock movements."),
        new(Inquiries, "Inquiries", "Customer inquiries and their status."),
        new(Sales, "Sales", "Void sales and see revenue and profit."),
        new(Reports, "Reports", "Inquiry demand and stock reports."),
        new(Users, "Users", "Staff and investor accounts."),
        new(SystemConfig, "System Config", "System settings that tune the shop.", SuperAdminOnly: true),
        new(Roles, "Roles", "Which modules each role can open.", SuperAdminOnly: true),
    ];

    public static bool IsKnown(string key) => All.Any(p => p.Key == key);

    /// <summary>True for a module only the SuperAdmin role may hold (System Config, Roles).</summary>
    public static bool IsSuperAdminOnly(string key) => All.Any(p => p.Key == key && p.SuperAdminOnly);
}
