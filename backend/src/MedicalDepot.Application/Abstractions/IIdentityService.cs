namespace MedicalDepot.Application.Abstractions;

/// <summary>An account as the use cases see it: no password hash, no Identity types.</summary>
public sealed record UserAccount(string Id, string Username, string FullName, string[] Roles);

/// <summary>Why the identity store refused an operation (e.g. code <c>PasswordTooShort</c>).</summary>
public sealed record IdentityFailure(string Code, string Description);

/// <summary>The created account, or the reasons it could not be created.</summary>
public sealed record CreateUserOutcome(UserAccount? User, IReadOnlyList<IdentityFailure> Failures)
{
    public bool Succeeded => User is not null;
}

/// <summary>The user and role store (ASP.NET Core Identity in Infrastructure).</summary>
public interface IIdentityService
{
    /// <summary>
    /// Checks a username and password, doing the lockout bookkeeping: a wrong password counts as a failed attempt and a
    /// correct one resets the count. Returns null for an unknown, locked or wrong account; those responses take as long as a
    /// real password check so they cannot be told apart by timing.
    /// </summary>
    Task<UserAccount?> CheckCredentialsAsync(string username, string password);

    /// <summary>Every account with its roles, ordered by username.</summary>
    Task<IReadOnlyList<UserAccount>> ListUsersAsync();

    /// <summary>Creates an account (the store applies its password and username rules) and gives it <paramref name="role"/>.</summary>
    Task<CreateUserOutcome> CreateUserAsync(string username, string fullName, string password, string role);

    /// <summary>How many accounts hold each role, by role name (roles nobody holds are absent).</summary>
    Task<IReadOnlyDictionary<string, int>> CountUsersByRoleAsync();
}
