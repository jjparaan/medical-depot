using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Auth;

public record LoginRequest(string Username, string Password);

public record LoginResponse(
    string AccessToken, DateTimeOffset ExpiresAt, string Id, string Username, string FullName, string[] Roles, string[] Permissions);

/// <summary>Exchanges a username and password for an access token, the account's roles and its current permissions.</summary>
public sealed class Login(IIdentityService identity, ITokenService tokens, IPermissionStore permissions)
{
    public const string InvalidCredentialsMessage = "Invalid username or password.";
    public const string AccountLockedMessage = "Your account is locked after 3 failed sign-in attempts. Please contact an administrator to unlock it.";

    public async Task<Result<LoginResponse>> ExecuteAsync(LoginRequest request)
    {
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(request.Username)) errors.Add("username", "Username is required.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("password", "Password is required.");
        if (errors.Any) return errors;

        // Unknown, inactive and wrong-password accounts all get the same answer. A locked account is told it is locked, so the
        // person knows why even the right password no longer works (and that an administrator can fix it).
        var check = await identity.CheckCredentialsAsync(request.Username.Trim(), request.Password);
        if (check.IsLockedOut) return Result<LoginResponse>.Forbidden(AccountLockedMessage);
        if (check.User is not { } user) return Result<LoginResponse>.Unauthorized(InvalidCredentialsMessage);

        var token = tokens.Create(user);
        return new LoginResponse(
            token.Token, token.ExpiresAt, user.Id, user.Username, user.FullName, user.Roles, permissions.For(user.Roles));
    }
}
