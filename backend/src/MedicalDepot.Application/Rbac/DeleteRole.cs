using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedicalDepot.Application.Rbac;

/// <summary>
/// Deletes a custom role and its grants, only when no account holds it (accounts are never moved implicitly). With tens of
/// accounts, a person given the role in the instant between the count and the delete is an accepted limit.
/// </summary>
public sealed class DeleteRole(IAppDbContext db, IIdentityService identity, IPermissionStore permissions, IAuditLog audit, ILogger<DeleteRole> logger)
{
    public async Task<Result<RolesResponse>> ExecuteAsync(string name)
    {
        var existing = await identity.ListRoleNamesAsync();
        var current = existing.FirstOrDefault(r => string.Equals(r, name?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (current is null) return Result<RolesResponse>.NotFound();

        if (Roles.IsBuiltIn(current)) return new ValidationErrors().Add("name", RoleMessages.BuiltInDelete);

        var counts = await identity.CountUsersByRoleAsync();
        if (counts.TryGetValue(current, out var accounts) && accounts > 0)
            return Result<RolesResponse>.Conflict(RoleMessages.InUse(accounts));

        try
        {
            await using var transaction = await db.BeginTransactionAsync();
            switch (await identity.DeleteRoleAsync(current))
            {
                case RoleWrite.NotFound:
                    return Result<RolesResponse>.NotFound();
                case RoleWrite.Conflict:
                    return Result<RolesResponse>.Conflict(RoleMessages.Conflict); // leaving the transaction rolls it back
            }

            db.RolePermissions.RemoveRange(await db.RolePermissions.Where(r => r.RoleName == current).ToListAsync());
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception ex) when (DbErrors.IsLostRace(ex))
        {
            return Result<RolesResponse>.Conflict(RoleMessages.Conflict);
        }

        await audit.TryRecordAndSaveAsync(logger, new AuditRecord(
            AuditAreas.Roles, "role.deleted", $"Deleted role {current}", "Role", current, current));

        await permissions.RefreshAfterWriteAsync(db, logger);
        return await GetRoleMatrix.LoadAsync(db, identity);
    }
}
