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
