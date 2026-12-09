using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Users;

/// <summary>
/// Lifts the lock an account earned with repeated wrong passwords. Only a SuperAdmin may do it; unlocking an account that is
/// not locked changes nothing.
/// </summary>
public sealed class UnlockUser(IIdentityService identity, IPermissionStore permissions)
{
    public async Task<Result<UserDto>> ExecuteAsync(string id, CurrentUser caller)
    {
        var target = await identity.FindUserAsync(id);
        if (target is null || !UserPolicy.CanSee(caller, target)) return Result<UserDto>.NotFound();
        if (!UserPolicy.CanUnlock(caller, target))
            return Result<UserDto>.Forbidden(target.Id == caller.Id
                ? "You cannot change your own account here."
                : "Only a SuperAdmin can unlock accounts.");

        var unlocked = await identity.UnlockUserAsync(id);
        return unlocked is null ? Result<UserDto>.NotFound() : UserDto.From(unlocked, caller, permissions);
    }
}
