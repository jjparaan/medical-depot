using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Auth;

/// <summary>
/// In-memory snapshot of the stored role grants, read synchronously on every authorization check so requests never
/// wait on the database. Loaded at startup by <see cref="IdentitySeeder"/> and refreshed after every successful write.
/// It is process-local: with several API instances, the others pick a change up only when they restart (or write a grant themselves).
/// SuperAdmin is not stored: it always has every registered permission.
/// </summary>
public class PermissionCache
{
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private volatile IReadOnlyDictionary<string, IReadOnlySet<string>> _grants = new Dictionary<string, IReadOnlySet<string>>();

    /// <summary>
    /// Replaces the snapshot with the current database contents. Query and publish are serialised, so with concurrent writes
    /// each refresh starts after its own commit and the last one to run publishes the newest data (never an older query result).
    /// </summary>
    public virtual async Task RefreshAsync(AppDbContext db, CancellationToken cancellationToken = default)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            var rows = await db.RolePermissions.AsNoTracking().ToListAsync(cancellationToken);
            _grants = rows.GroupBy(r => r.RoleName)
                .ToDictionary(g => g.Key, g => (IReadOnlySet<string>)g.Select(r => r.Permission).ToHashSet());
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>True when any of the roles has the permission.</summary>
    public bool Has(IEnumerable<string> roles, string permission)
    {
        var grants = _grants;
        foreach (var role in roles)
        {
            if (role == Roles.SuperAdmin && Permissions.IsKnown(permission)) return true;
            if (grants.TryGetValue(role, out var set) && set.Contains(permission)) return true;
        }
        return false;
    }

    /// <summary>The permissions held by any of the roles, in registry order.</summary>
    public string[] For(IEnumerable<string> roles)
    {
        var list = roles as IReadOnlyCollection<string> ?? roles.ToList();
        return Permissions.All.Where(p => Has(list, p.Key)).Select(p => p.Key).ToArray();
    }
}
