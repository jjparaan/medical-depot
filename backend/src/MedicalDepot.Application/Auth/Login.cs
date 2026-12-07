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

    public async Task<Result<LoginResponse>> ExecuteAsync(LoginRequest request)
    {
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(request.Username)) errors.Add("username", "Username is required.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("password", "Password is required.");
        if (errors.Any) return errors;

        // Unknown, locked and wrong-password accounts all get the same answer.
        var user = await identity.CheckCredentialsAsync(request.Username.Trim(), request.Password);
        if (user is null) return Result<LoginResponse>.Unauthorized(InvalidCredentialsMessage);

        var token = tokens.Create(user);
        return new LoginResponse(
            token.Token, token.ExpiresAt, user.Id, user.Username, user.FullName, user.Roles, permissions.For(user.Roles));
    }
}
