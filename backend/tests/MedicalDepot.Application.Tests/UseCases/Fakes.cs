using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Auth;
using Microsoft.Extensions.Logging;

namespace MedicalDepot.Application.Tests.UseCases;

/// <summary>An in-memory identity store: enough to exercise the use cases without ASP.NET Core Identity.</summary>
internal sealed class FakeIdentityService : IIdentityService
{
    public List<(UserAccount Account, string Password)> Users { get; } = [];
    public List<IdentityFailure> NextCreateFailures { get; } = [];
    public int CheckCalls { get; private set; }

    public Task<CredentialCheck> CheckCredentialsAsync(string username, string password)
    {
        CheckCalls++;
        var named = Users.FirstOrDefault(u => u.Account.Username == username);
        if (named.Account is { IsLockedOut: true }) return Task.FromResult(new CredentialCheck(null, true));
        var match = Users.FirstOrDefault(u => u.Account.Username == username && u.Password == password);
        return Task.FromResult(match.Account is null ? CredentialCheck.Failed : new CredentialCheck(match.Account));
    }

    public Task<IReadOnlyList<UserAccount>> ListUsersAsync() =>
        Task.FromResult<IReadOnlyList<UserAccount>>(Users.Select(u => u.Account).OrderBy(u => u.Username).ToList());

    public Task<CreateUserOutcome> CreateUserAsync(string username, string fullName, string password, string role)
    {
        if (NextCreateFailures.Count > 0)
            return Task.FromResult(new CreateUserOutcome(null, NextCreateFailures.ToList()));
        var account = new UserAccount(Guid.NewGuid().ToString(), username, fullName, [role]);
        Users.Add((account, password));
        return Task.FromResult(new CreateUserOutcome(account, []));
    }

    public List<IdentityFailure> NextResetFailures { get; } = [];
    public List<(string Id, string Password)> PasswordResets { get; } = [];

    public Task<UserAccount?> FindUserAsync(string id) =>
        Task.FromResult<UserAccount?>(Users.Select(u => u.Account).FirstOrDefault(a => a.Id == id));

    public Task<UserAccount?> UpdateUserAsync(string id, string fullName, string role, bool isActive)
    {
        var index = Users.FindIndex(u => u.Account.Id == id);
        if (index < 0) return Task.FromResult<UserAccount?>(null);
        var updated = Users[index].Account with { FullName = fullName, Roles = [role], IsActive = isActive };
        Users[index] = (updated, Users[index].Password);
        return Task.FromResult<UserAccount?>(updated);
    }

    public Task<IReadOnlyList<IdentityFailure>?> ResetPasswordAsync(string id, string newPassword)
    {
        if (!Users.Any(u => u.Account.Id == id)) return Task.FromResult<IReadOnlyList<IdentityFailure>?>(null);
        if (NextResetFailures.Count > 0) return Task.FromResult<IReadOnlyList<IdentityFailure>?>(NextResetFailures.ToList());
        PasswordResets.Add((id, newPassword));
        return Task.FromResult<IReadOnlyList<IdentityFailure>?>([]);
    }

    public Task<UserAccount?> UnlockUserAsync(string id)
    {
        var index = Users.FindIndex(u => u.Account.Id == id);
        if (index < 0) return Task.FromResult<UserAccount?>(null);
        var updated = Users[index].Account with { IsLockedOut = false };
        Users[index] = (updated, Users[index].Password);
        return Task.FromResult<UserAccount?>(updated);
    }

    public Task<bool> IsSessionCurrentAsync(string id, string securityStamp) =>
        Task.FromResult(Users.Any(u => u.Account.Id == id && u.Account.IsActive && u.Account.SecurityStamp == securityStamp));

    public Task<IReadOnlyDictionary<string, int>> CountUsersByRoleAsync() =>
        Task.FromResult<IReadOnlyDictionary<string, int>>(Users.SelectMany(u => u.Account.Roles).GroupBy(r => r).ToDictionary(g => g.Key, g => g.Count()));

    /// <summary>Every role name in the store; starts with the built-in four.</summary>
    public List<string> RoleNames { get; } = [.. Roles.BuiltIn];

    /// <summary>The roles whose members had their sessions ended, in call order.</summary>
    public List<string> SessionsEnded { get; } = [];

    public Task<IReadOnlyList<string>> ListRoleNamesAsync() => Task.FromResult<IReadOnlyList<string>>(RoleNames.ToList());

    public Task<RoleWrite> CreateRoleAsync(string name)
    {
        if (RoleNames.Any(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase))) return Task.FromResult(RoleWrite.NameTaken);
        RoleNames.Add(name);
        return Task.FromResult(RoleWrite.Done);
    }

    public Task<RoleWrite> RenameRoleAsync(string name, string newName)
    {
        var index = RoleNames.FindIndex(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return Task.FromResult(RoleWrite.NotFound);
        if (RoleNames.Where((r, i) => i != index).Any(r => string.Equals(r, newName, StringComparison.OrdinalIgnoreCase)))
            return Task.FromResult(RoleWrite.NameTaken);

        var old = RoleNames[index];
        RoleNames[index] = newName;
        for (var i = 0; i < Users.Count; i++)
            if (Users[i].Account.Roles.Contains(old))
                Users[i] = (Users[i].Account with { Roles = Users[i].Account.Roles.Select(r => r == old ? newName : r).ToArray() }, Users[i].Password);
        return Task.FromResult(RoleWrite.Done);
    }

    public Task<RoleWrite> DeleteRoleAsync(string name)
    {
        var removed = RoleNames.RemoveAll(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(removed > 0 ? RoleWrite.Done : RoleWrite.NotFound);
    }

    public Task<int> EndSessionsInRoleAsync(string name)
    {
        SessionsEnded.Add(name);
        return Task.FromResult(Users.Count(u => u.Account.Roles.Contains(name)));
    }
}

internal sealed class FakeTokenService : ITokenService
{
    public AccessToken Create(UserAccount user) => new("token-for-" + user.Username, DateTimeOffset.UnixEpoch);
}

/// <summary>Grants from a fixed table; SuperAdmin holds everything, as in the real store.</summary>
internal sealed class FakePermissionStore(Dictionary<string, string[]> grants) : IPermissionStore
{
    public bool Has(IEnumerable<string> roles, string permission) =>
        roles.Any(r => r == Roles.SuperAdmin || (grants.TryGetValue(r, out var held) && held.Contains(permission)));

    public string[] For(IEnumerable<string> roles)
    {
        var list = roles.ToList();
        return Permissions.All.Where(p => Has(list, p.Key)).Select(p => p.Key).ToArray();
    }

    public Task RefreshAfterWriteAsync(IAppDbContext db, ILogger logger) => Task.CompletedTask;
}

/// <summary>The default grants of the editable built-in roles, plus any extra roles a test needs.</summary>
internal static class TestGrants
{
    public static FakePermissionStore Defaults(Dictionary<string, string[]>? extra = null)
    {
        var grants = new Dictionary<string, string[]>
        {
            [Roles.Owner] = [Permissions.Dashboard, Permissions.Products, Permissions.Inquiries, Permissions.Reports, Permissions.Users],
            [Roles.Staff] = [Permissions.Products, Permissions.Inquiries],
            [Roles.Investor] = [Permissions.Dashboard, Permissions.Reports],
        };
        if (extra is not null)
            foreach (var (role, held) in extra) grants[role] = held;
        return new FakePermissionStore(grants);
    }
}
