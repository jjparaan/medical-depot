using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Users;

/// <summary>Who may manage whose account. One place, so the list (which tells the UI) and the changes (which enforce it) agree.</summary>
public static class UserPolicy
{
    public const string BeyondAccessReason = "That account has more access than you.";

    /// <summary>
    /// True for a SuperAdmin caller, and otherwise when every module <paramref name="role"/> holds is a module the caller
    /// holds (a role with no modules always qualifies). This is what stops someone with the Users module from handing out,
    /// or taking over accounts with, more access than their own.
    /// </summary>
    public static bool WithinAccess(CurrentUser caller, string role, IPermissionStore permissions)
    {
        if (caller.Roles.Contains(Roles.SuperAdmin)) return true;
        var mine = permissions.For(caller.Roles);
        return permissions.For([role]).All(mine.Contains);
    }

    public const string RoleUnavailableMessage = "That role is not available to you.";

    /// <summary>
    /// The roles the caller may give to an account: Staff and Investor (every Users-module holder, as always), then each custom
    /// role within the caller's own access, by name. Owner and SuperAdmin are never assignable through the API.
    /// </summary>
    public static string[] AssignableRoles(CurrentUser caller, IEnumerable<string> roleNames, IPermissionStore permissions) =>
        new[] { Roles.Staff, Roles.Investor }
            .Concat(roleNames
                .Where(name => !Roles.IsBuiltIn(name) && WithinAccess(caller, name, permissions))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
            .ToArray();

    /// <summary>
    /// Anyone with the Users module manages Staff and Investor accounts, and accounts on a custom role that is within their own
    /// access. Owner accounts are managed by a SuperAdmin only. SuperAdmin accounts are never changed through the API, and
    /// nobody manages their own account here (it could lock them out).
    /// </summary>
    public static bool CanManage(CurrentUser caller, UserAccount target, IPermissionStore permissions)
    {
        if (target.Id == caller.Id) return false;
        if (target.Roles.Contains(Roles.SuperAdmin)) return false;
        if (target.Roles.Contains(Roles.Owner)) return caller.Roles.Contains(Roles.SuperAdmin);
        return target.Roles.All(role => Roles.IsBuiltIn(role) || WithinAccess(caller, role, permissions));
    }

    /// <summary>The reason <see cref="CanManage"/> is false, for the 403 message.</summary>
    public static string RefusalReason(CurrentUser caller, UserAccount target) =>
        target.Id == caller.Id ? "You cannot change your own account here."
        : target.Roles.Contains(Roles.SuperAdmin) ? "SuperAdmin accounts cannot be changed here."
        : target.Roles.Contains(Roles.Owner) ? "Only a SuperAdmin can manage Owner accounts."
        : BeyondAccessReason;

    /// <summary>Only a SuperAdmin lifts a lockout (an account locked for repeated wrong passwords), on any account but their own.</summary>
    public static bool CanUnlock(CurrentUser caller, UserAccount target) =>
        caller.Roles.Contains(Roles.SuperAdmin) && target.Id != caller.Id;

    /// <summary>SuperAdmin accounts are invisible to everyone but a SuperAdmin.</summary>
    public static bool CanSee(CurrentUser caller, UserAccount target) =>
        !target.Roles.Contains(Roles.SuperAdmin) || caller.Roles.Contains(Roles.SuperAdmin);
}
