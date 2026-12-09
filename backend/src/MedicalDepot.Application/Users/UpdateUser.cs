using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Users;

public record UpdateUserRequest(string FullName, string Role, bool IsActive);

/// <summary>
/// Changes an account's name, role (to one the caller may assign) and whether it can sign in. The account's current sign-ins
/// end when its role or active flag changes. An Owner account keeps its role (only the name and active flag change, and
/// only a SuperAdmin may do that).
/// </summary>
public sealed class UpdateUser(IIdentityService identity, IPermissionStore permissions)
{
    public async Task<Result<UserDto>> ExecuteAsync(string id, UpdateUserRequest request, CurrentUser caller)
    {
        var target = await identity.FindUserAsync(id);
        if (target is null || !UserPolicy.CanSee(caller, target)) return Result<UserDto>.NotFound();
        if (!UserPolicy.CanManage(caller, target, permissions)) return Result<UserDto>.Forbidden(UserPolicy.RefusalReason(caller, target));

        var errors = new ValidationErrors();
        var fullName = request.FullName?.Trim() ?? "";
        if (fullName.Length == 0) errors.Add("fullName", "Full name is required.");
        else if (fullName.Length > 200) errors.Add("fullName", "Full name must be 200 characters or fewer.");

        var currentRole = target.Roles.FirstOrDefault() ?? "";
        if (currentRole == Roles.Owner)
        {
            if (request.Role != Roles.Owner) errors.Add("role", "The Owner role cannot be changed here.");
        }
        else
        {
            var assignable = UserPolicy.AssignableRoles(caller, await identity.ListRoleNamesAsync(), permissions);
            if (!assignable.Contains(request.Role)) errors.Add("role", UserPolicy.RoleUnavailableMessage);
        }
        if (errors.Any) return errors;

        var updated = await identity.UpdateUserAsync(id, fullName, request.Role, request.IsActive);
        return updated is null ? Result<UserDto>.NotFound() : UserDto.From(updated, caller, permissions);
    }
}
