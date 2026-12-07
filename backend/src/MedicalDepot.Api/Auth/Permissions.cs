namespace MedicalDepot.Api.Auth;

public sealed record PermissionDefinition(string Key, string Label, string Description);

/// <summary>
/// The permission registry. A permission is a module: it grants the module's screens and its API (read and write).
/// The order here is the order everywhere (menus, the Roles matrix, <c>permissions</c> in /api/auth/me).
/// </summary>
public static class Permissions
{
    public const string Dashboard = "dashboard";
    public const string Products = "products";
    public const string Inquiries = "inquiries";
    public const string Users = "users";
    public const string SystemConfig = "system_config";
    public const string Roles = "roles";

    public static readonly IReadOnlyList<PermissionDefinition> All =
    [
        new(Dashboard, "Dashboard", "Stock and inquiry summary figures."),
        new(Products, "Products", "Products, categories and stock movements."),
        new(Inquiries, "Inquiries", "Customer inquiries and their status."),
        new(Users, "Users", "Staff and investor accounts."),
        new(SystemConfig, "System Config", "System settings that tune the shop."),
        new(Roles, "Roles", "Which modules each role can open."),
    ];

    public static bool IsKnown(string key) => All.Any(p => p.Key == key);

    /// <summary>The name of the authorization policy that requires <paramref name="key"/>.</summary>
    public static string PolicyName(string key) => "permission:" + key;
}
