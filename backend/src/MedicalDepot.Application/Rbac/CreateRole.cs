using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Rbac;

public record CreateRoleRequest(string? Name);

/// <summary>Creates a custom role with no modules. The name is checked against every existing role, ignoring case.</summary>
public sealed class CreateRole(IAppDbContext db, IIdentityService identity)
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
            if (await identity.CreateRoleAsync(name) == RoleWrite.NameTaken)
                return errors.Add("name", RoleMessages.NameTaken);
        }
        catch (Exception ex) when (DbErrors.IsLostRace(ex))
        {
            return Result<RolesResponse>.Conflict(RoleMessages.Conflict);
        }

        return await GetRoleMatrix.LoadAsync(db, identity);
    }
}
