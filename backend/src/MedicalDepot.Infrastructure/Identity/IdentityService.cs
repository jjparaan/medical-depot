using MedicalDepot.Application.Abstractions;
using MedicalDepot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Infrastructure.Identity;

/// <summary>The user and role store, backed by ASP.NET Core Identity.</summary>
public sealed class IdentityService(UserManager<AppUser> users, AppDbContext db) : IIdentityService
{
    // Verified against when the account is unknown or locked, so those responses take as long as a real password check.
    private static string? _dummyHash;

    public async Task<UserAccount?> CheckCredentialsAsync(string username, string password)
    {
        var user = await users.FindByNameAsync(username);
        if (user is null || await users.IsLockedOutAsync(user))
        {
            _dummyHash ??= users.PasswordHasher.HashPassword(new AppUser(), Guid.NewGuid().ToString("N"));
            users.PasswordHasher.VerifyHashedPassword(new AppUser(), _dummyHash, password);
            return null;
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return null;
        }

        await users.ResetAccessFailedCountAsync(user);
        var roles = await users.GetRolesAsync(user);
        return new UserAccount(user.Id, user.UserName!, user.FullName, roles.ToArray());
    }

    // One role lookup per user is fine: a shop has tens of accounts, not thousands.
    public async Task<IReadOnlyList<UserAccount>> ListUsersAsync()
    {
        var all = await users.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync();
        var result = new List<UserAccount>();
        foreach (var user in all)
        {
            var roles = await users.GetRolesAsync(user);
            result.Add(new UserAccount(user.Id, user.UserName!, user.FullName, roles.ToArray()));
        }
        return result;
    }

    public async Task<CreateUserOutcome> CreateUserAsync(string username, string fullName, string password, string role)
    {
        var user = new AppUser { UserName = username, FullName = fullName };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            return new CreateUserOutcome(null, result.Errors.Select(e => new IdentityFailure(e.Code, e.Description)).ToList());

        await users.AddToRoleAsync(user, role);
        return new CreateUserOutcome(new UserAccount(user.Id, username, fullName, [role]), []);
    }

    public async Task<IReadOnlyDictionary<string, int>> CountUsersByRoleAsync() =>
        await db.UserRoles
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name)
            .GroupBy(name => name)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Name!, x => x.Count);
}
