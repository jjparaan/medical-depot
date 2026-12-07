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
        if (user is null || !user.IsActive || await users.IsLockedOutAsync(user))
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
        return await ToAccountAsync(user);
    }

    private async Task<UserAccount> ToAccountAsync(AppUser user) =>
        new(user.Id, user.UserName!, user.FullName, (await users.GetRolesAsync(user)).ToArray(), user.IsActive, user.SecurityStamp ?? "");

    // One role lookup per user is fine: a shop has tens of accounts, not thousands.
    public async Task<IReadOnlyList<UserAccount>> ListUsersAsync()
    {
        var all = await users.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync();
        var result = new List<UserAccount>();
        foreach (var user in all) result.Add(await ToAccountAsync(user));
        return result;
    }

    public async Task<CreateUserOutcome> CreateUserAsync(string username, string fullName, string password, string role)
    {
        var user = new AppUser { UserName = username, FullName = fullName };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            return new CreateUserOutcome(null, result.Errors.Select(e => new IdentityFailure(e.Code, e.Description)).ToList());

        await users.AddToRoleAsync(user, role);
        return new CreateUserOutcome(new UserAccount(user.Id, username, fullName, [role], true, user.SecurityStamp ?? ""), []);
    }

    public async Task<UserAccount?> FindUserAsync(string id)
    {
        var user = await users.FindByIdAsync(id);
        return user is null ? null : await ToAccountAsync(user);
    }

    public async Task<UserAccount?> UpdateUserAsync(string id, string fullName, string role, bool isActive)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return null;

        var currentRoles = await users.GetRolesAsync(user);
        var sessionAffected = user.IsActive != isActive || !(currentRoles.Count == 1 && currentRoles[0] == role);

        user.FullName = fullName;
        user.IsActive = isActive;
        await users.UpdateAsync(user);
        if (!(currentRoles.Count == 1 && currentRoles[0] == role))
        {
            await users.RemoveFromRolesAsync(user, currentRoles);
            await users.AddToRoleAsync(user, role);
        }
        if (sessionAffected) await users.UpdateSecurityStampAsync(user);

        return await ToAccountAsync((await users.FindByIdAsync(id))!);
    }

    public async Task<IReadOnlyList<IdentityFailure>?> ResetPasswordAsync(string id, string newPassword)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return null;

        // Check the password rules first so a refused password never leaves the account without one.
        var failures = new List<IdentityFailure>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, user, newPassword);
            failures.AddRange(result.Errors.Select(e => new IdentityFailure(e.Code, e.Description)));
        }
        if (failures.Count > 0) return failures;

        await users.RemovePasswordAsync(user);
        await users.AddPasswordAsync(user, newPassword);
        // A reset also clears a failed-attempt lockout, and ends every session that used the old password.
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        await users.UpdateSecurityStampAsync(user);
        return [];
    }

    public async Task<bool> IsSessionCurrentAsync(string id, string securityStamp)
    {
        var state = await users.Users.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new { u.IsActive, u.SecurityStamp })
            .FirstOrDefaultAsync();
        return state is { IsActive: true } && state.SecurityStamp == securityStamp;
    }

    public async Task<IReadOnlyDictionary<string, int>> CountUsersByRoleAsync() =>
        await db.UserRoles
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name)
            .GroupBy(name => name)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Name!, x => x.Count);
}
