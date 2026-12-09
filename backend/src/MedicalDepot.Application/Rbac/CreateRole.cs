using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedicalDepot.Application.Rbac;

public record CreateRoleRequest(string? Name);

/// <summary>
/// Creates a custom role with no modules. The name is checked against every existing role, ignoring case. Grants stored under
/// the name (left behind when a matrix save raced a rename or delete) are removed in the same transaction, so a new role never
/// starts with modules nobody gave it.
/// </summary>
public sealed class CreateRole(IAppDbContext db, IIdentityService identity, IPermissionStore permissions, ILogger<CreateRole> logger)
{
    public async Task<Result<RolesResponse>> ExecuteAsync(CreateRoleRequest request)
    {
        var errors = new ValidationErrors();
        var name = RoleNameRules.Validate(request.Name, "name", errors);
        if (name is null) return errors;

        var existing = await identity.ListRoleNamesAsync();
        if (existing.Any(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase)))
            return errors.Add("name", RoleMessages.NameTaken);

        try
        {
            await using var transaction = await db.BeginTransactionAsync();
            switch (await identity.CreateRoleAsync(name))
            {
                case RoleWrite.NameTaken:
                    return errors.Add("name", RoleMessages.NameTaken);
                case RoleWrite.Conflict:
                    return Result<RolesResponse>.Conflict(RoleMessages.Conflict); // leaving the transaction rolls it back
            }

            db.RolePermissions.RemoveRange(await db.RolePermissions.Where(r => r.RoleName == name).ToListAsync());
            await db.SaveChangesAsync();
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
