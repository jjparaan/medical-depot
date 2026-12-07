using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Auth;

public record PermissionDto(string Key, string Label, string Description, bool SuperAdminOnly);

public record RoleDto(string Name, bool Locked, string[] Permissions, int UserCount);

public record RolesResponse(PermissionDto[] Permissions, RoleDto[] Roles);

public record UpdateRoleItem(string? Name, List<string?>? Permissions);

public record UpdateRolesRequest(List<UpdateRoleItem?>? Roles);

public static class RoleEndpoints
{
    private const string ReservedMessage = "Only SuperAdmin can hold the 'roles' and 'system_config' modules.";

    // There are deliberately no create/delete routes: the four roles are fixed, only their grants change.
    public static IEndpointRouteBuilder MapRoles(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/roles").RequirePermission(Permissions.Roles);
        group.MapGet("/", List);
        group.MapPut("/", Update);
        return app;
    }

    private static async Task<IResult> List(AppDbContext db) => Results.Ok(await LoadAsync(db));

    private static async Task<IResult> Update(
        UpdateRolesRequest request, AppDbContext db, PermissionCache cache, ILogger<PermissionCache> logger)
    {
        var errors = new ValidationErrors();
        var items = request.Roles;
        if (items is null || items.Count == 0)
            return errors.Add("roles", "Provide at least one role to update.").ToResult();

        // Validate every item first so one bad entry saves nothing. Errors are keyed by the index in the request array.
        var wanted = new Dictionary<string, HashSet<string>>();
        for (var index = 0; index < items.Count; index++)
        {
            var key = $"roles[{index}]";
            var item = items[index];
            var name = item?.Name?.Trim() ?? "";
            if (name.Length == 0)
            {
                errors.Add($"{key}.name", "Role name is required.");
                continue;
            }
            var role = Roles.All.FirstOrDefault(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
            if (role is null)
            {
                errors.Add($"{key}.name", "Role not found.");
                continue;
            }
            if (role == Roles.SuperAdmin)
            {
                errors.Add($"{key}.name", "SuperAdmin always has full access and cannot be changed.");
                continue;
            }
            if (wanted.ContainsKey(role))
            {
                errors.Add($"{key}.name", "This role appears more than once.");
                continue;
            }

            var permissions = ValidatePermissions(errors, $"{key}.permissions", item!.Permissions);
            if (permissions is not null) wanted[role] = permissions;
        }
        if (errors.Any) return errors.ToResult();

        var names = wanted.Keys.ToList();
        var existing = await db.RolePermissions.Where(r => names.Contains(r.RoleName)).ToListAsync();
        db.RolePermissions.RemoveRange(existing.Where(r => !wanted[r.RoleName].Contains(r.Permission)));
        foreach (var (role, permissions) in wanted)
            foreach (var permission in permissions.Where(p => !existing.Any(r => r.RoleName == role && r.Permission == p)))
                db.RolePermissions.Add(new RolePermission { RoleName = role, Permission = permission });

        if (db.ChangeTracker.HasChanges())
        {
            try
            {
                await db.SaveChangesAsync();
            }
            catch (Exception ex) when (IsLostRace(ex))
            {
                // Another administrator saved the same role at the same moment; nothing from this request was stored.
                return Results.Problem(
                    title: "These roles were changed by someone else. Reload and try again.",
                    statusCode: StatusCodes.Status409Conflict);
            }
            await cache.RefreshAfterWriteAsync(db, logger);
        }

        return Results.Ok(await LoadAsync(db));
    }

    /// <summary>Checks every key against the registry (the list may be empty: the role then has no access) and de-duplicates. Null on error.</summary>
    private static HashSet<string>? ValidatePermissions(ValidationErrors errors, string field, List<string?>? raw)
    {
        if (raw is null)
        {
            errors.Add(field, "Permissions are required (send an empty list for no access).");
            return null;
        }

        var result = new HashSet<string>();
        var valid = true;
        var reserved = false;
        foreach (var entry in raw)
        {
            var text = entry?.Trim() ?? "";
            var known = Permissions.All.FirstOrDefault(p => string.Equals(p.Key, text, StringComparison.OrdinalIgnoreCase));
            if (known is null)
            {
                errors.Add(field, $"Unknown permission '{text}'.");
                valid = false;
            }
            else if (known.SuperAdminOnly)
            {
                // One message per role, however many reserved modules were ticked.
                if (!reserved) errors.Add(field, ReservedMessage);
                reserved = true;
                valid = false;
            }
            else result.Add(known.Key);
        }
        return valid ? result : null;
    }

    /// <summary>Only a unique-key collision or a concurrency conflict means another save won the race; every other database failure is a real error.</summary>
    public static bool IsLostRace(Exception ex) =>
        ex is DbUpdateConcurrencyException
        || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } };

    private static async Task<RolesResponse> LoadAsync(AppDbContext db)
    {
        var grants = (await db.RolePermissions.AsNoTracking().ToListAsync())
            .GroupBy(r => r.RoleName).ToDictionary(g => g.Key, g => g.Select(r => r.Permission).ToHashSet());
        var counts = await db.UserRoles
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name)
            .GroupBy(name => name)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Name!, x => x.Count);

        var roles = Roles.All.Select(name => new RoleDto(
            name,
            Locked: name == Roles.SuperAdmin,
            Permissions: Permissions.All
                // A stored grant of a SuperAdmin-only module to another role (stale or hand-inserted) grants nothing, so it is not shown either.
                .Where(p => name == Roles.SuperAdmin || (!p.SuperAdminOnly && grants.TryGetValue(name, out var set) && set.Contains(p.Key)))
                .Select(p => p.Key).ToArray(),
            UserCount: counts.TryGetValue(name, out var count) ? count : 0));

        return new RolesResponse(
            Permissions.All.Select(p => new PermissionDto(p.Key, p.Label, p.Description, p.SuperAdminOnly)).ToArray(),
            roles.ToArray());
    }
}
