namespace MedicalDepot.Domain.Auth;

public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string Owner = "Owner";
    public const string Staff = "Staff";
    public const string Investor = "Investor";

    /// <summary>Every role, in the order the Roles screen lists them.</summary>
    public static readonly string[] All = [SuperAdmin, Owner, Staff, Investor];
}
