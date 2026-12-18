using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using Microsoft.Extensions.Logging;

namespace MedicalDepot.Application.Users;

public record UpdateUserRequest(string FullName, string Role, bool IsActive);

/// <summary>
/// Changes an account's name, role (to one the caller may assign) and whether it can sign in. The account's current sign-ins
/// end when its role or active flag changes. An Owner account keeps its role (only the name and active flag change, and
/// only a SuperAdmin may do that).
/// </summary>
public sealed class UpdateUser(IIdentityService identity, IPermissionStore permissions, IAuditLog audit, ILogger<UpdateUser> logger)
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
        if (updated is null) return Result<UserDto>.NotFound();

        // Compared from the account as it was read and as the store now holds it; an edit that changed nothing records nothing.
        var changes = new ChangeSet()
            .Add("Full name", target.FullName, updated.FullName)
            .Add("Role", currentRole, updated.Roles.FirstOrDefault() ?? "")
            .Add("Active", target.IsActive, updated.IsActive);
        if (changes.Any)
            await audit.TryRecordAndSaveAsync(logger, new AuditRecord(
                AuditAreas.Users, "user.updated", $"Edited account {updated.Username}", "User", updated.Id, updated.Username,
                changes.ToList()), caller);

        return UserDto.From(updated, caller, permissions);
    }
}
