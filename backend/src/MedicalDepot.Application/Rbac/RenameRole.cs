using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedicalDepot.Application.Rbac;

public record RenameRoleRequest(string? Name);

/// <summary>
/// Renames a custom role. The role, its grants and the end of its members' sessions are saved together or not at all: the
/// login token carries the role name, so without ending the sessions a renamed role's members would silently lose all access.
/// </summary>
public sealed class RenameRole(IAppDbContext db, IIdentityService identity, IPermissionStore permissions, ILogger<RenameRole> logger)
{
    public async Task<Result<RolesResponse>> ExecuteAsync(string name, RenameRoleRequest request)
    {
        var existing = await identity.ListRoleNamesAsync();
        var current = existing.FirstOrDefault(r => string.Equals(r, name?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (current is null) return Result<RolesResponse>.NotFound();

        var errors = new ValidationErrors();
        if (Roles.IsBuiltIn(current)) return errors.Add("name", RoleMessages.BuiltInRename);

        var newName = RoleNameRules.Validate(request.Name, "name", errors);
        if (newName is null) return errors;
        if (newName == current) return await GetRoleMatrix.LoadAsync(db, identity); // nothing to change, nobody is signed out

        var taken = existing.Any(r =>
            string.Equals(r, newName, StringComparison.OrdinalIgnoreCase) && !string.Equals(r, current, StringComparison.OrdinalIgnoreCase));
        if (taken) return errors.Add("name", RoleMessages.NameTaken);

        try
        {
            await using var transaction = await db.BeginTransactionAsync();
            switch (await identity.RenameRoleAsync(current, newName))
            {
                case RoleWrite.NotFound:
                    return Result<RolesResponse>.NotFound();
                case RoleWrite.NameTaken:
                    return errors.Add("name", RoleMessages.NameTaken);
                case RoleWrite.Conflict:
                    return Result<RolesResponse>.Conflict(RoleMessages.Conflict); // leaving the transaction rolls it back
            }

            // The grants are keyed by role name, so a rename replaces each row.
            var grants = await db.RolePermissions.Where(r => r.RoleName == current).ToListAsync();
            db.RolePermissions.RemoveRange(grants);
            db.RolePermissions.AddRange(grants.Select(g => new RolePermission { RoleName = newName, Permission = g.Permission }));
            await db.SaveChangesAsync();

            await identity.EndSessionsInRoleAsync(newName);
            await transaction.CommitAsync();
        }
        catch (Exception ex) when (DbErrors.IsLostRace(ex))
        {
            return Result<RolesResponse>.Conflict(RoleMessages.Conflict);
        }

        await permissions.RefreshAfterWriteAsync(db, logger);
        return await GetRoleMatrix.LoadAsync(db, identity);
    }
}
