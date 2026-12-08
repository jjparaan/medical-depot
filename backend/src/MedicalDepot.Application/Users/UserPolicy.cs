using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Users;

/// <summary>Who may manage whose account. One place, so the list (which tells the UI) and the changes (which enforce it) agree.</summary>
public static class UserPolicy
{
    /// <summary>The roles an account can be given or moved between through the API.</summary>
    public static readonly string[] AssignableRoles = [Roles.Staff, Roles.Investor];

    /// <summary>
    /// Anyone with the Users module manages Staff and Investor accounts. Owner accounts are managed by a SuperAdmin only.
    /// SuperAdmin accounts are never changed through the API, and nobody manages their own account here (it could lock them out).
    /// </summary>
    public static bool CanManage(CurrentUser caller, UserAccount target)
    {
        if (target.Id == caller.Id) return false;
        if (target.Roles.Contains(Roles.SuperAdmin)) return false;
        if (target.Roles.Contains(Roles.Owner)) return caller.Roles.Contains(Roles.SuperAdmin);
        return true;
    }

    /// <summary>The reason <see cref="CanManage"/> is false, for the 403 message.</summary>
    public static string RefusalReason(CurrentUser caller, UserAccount target) =>
        target.Id == caller.Id ? "You cannot change your own account here."
        : target.Roles.Contains(Roles.SuperAdmin) ? "SuperAdmin accounts cannot be changed here."
        : "Only a SuperAdmin can manage Owner accounts.";

    /// <summary>Only a SuperAdmin lifts a lockout (an account locked for repeated wrong passwords), on any account but their own.</summary>
    public static bool CanUnlock(CurrentUser caller, UserAccount target) =>
        caller.Roles.Contains(Roles.SuperAdmin) && target.Id != caller.Id;

    /// <summary>SuperAdmin accounts are invisible to everyone but a SuperAdmin.</summary>
    public static bool CanSee(CurrentUser caller, UserAccount target) =>
        !target.Roles.Contains(Roles.SuperAdmin) || caller.Roles.Contains(Roles.SuperAdmin);
}
