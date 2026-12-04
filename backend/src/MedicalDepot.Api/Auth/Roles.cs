namespace MedicalDepot.Api.Auth;

public static class Roles
{
    public const string Owner = "Owner";
    public const string Staff = "Staff";
    public const string Investor = "Investor";

    public static readonly string[] All = [Owner, Staff, Investor];
}

public static class Policies
{
    public const string StaffAccess = "StaffAccess";           // Owner + Staff
    public const string FinancialsAccess = "FinancialsAccess"; // Owner + Investor
    public const string OwnerOnly = "OwnerOnly";
}
