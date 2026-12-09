namespace MedicalDepot.Domain.Auth;

public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string Owner = "Owner";
    public const string Staff = "Staff";
    public const string Investor = "Investor";

    /// <summary>
    /// The four roles the system itself relies on, in the order the Roles screen lists them. They cannot be renamed or
    /// deleted. Every other role in the identity store is a custom role.
    /// </summary>
    public static readonly string[] BuiltIn = [SuperAdmin, Owner, Staff, Investor];

    /// <summary>True for the name of a built-in role (ignoring case).</summary>
    public static bool IsBuiltIn(string name) => BuiltIn.Contains(name, StringComparer.OrdinalIgnoreCase);
}
