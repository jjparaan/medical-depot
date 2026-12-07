using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;

namespace MedicalDepot.Api.Auth;

public record LoginRequest(string Username, string Password);

public record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, string Id, string Username, string FullName, string[] Roles);

public record MeResponse(string Id, string Username, string FullName, string[] Roles);

public static class AuthEndpoints
{
    public const string LoginRateLimitPolicy = "login";

    // Verified against when the account is unknown or locked, so those responses take as long as a real password check.
    private static string? _dummyHash;

    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");
        group.MapPost("/login", Login).AllowAnonymous().RequireRateLimiting(LoginRateLimitPolicy);
        group.MapGet("/me", Me).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> Login(LoginRequest request, UserManager<AppUser> users, TokenService tokens)
    {
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(request.Username)) errors.Add("username", "Username is required.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("password", "Password is required.");
        if (errors.Any) return errors.ToResult();

        var user = await users.FindByNameAsync(request.Username.Trim());
        if (user is null || await users.IsLockedOutAsync(user))
        {
            _dummyHash ??= users.PasswordHasher.HashPassword(new AppUser(), Guid.NewGuid().ToString("N"));
            users.PasswordHasher.VerifyHashedPassword(new AppUser(), _dummyHash, request.Password);
            return InvalidCredentials();
        }

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            return InvalidCredentials();
        }

        await users.ResetAccessFailedCountAsync(user);
        var roles = await users.GetRolesAsync(user);
        var (token, expiresAt) = tokens.Create(user, roles);
        return Results.Ok(new LoginResponse(token, expiresAt, user.Id, user.UserName!, user.FullName, roles.ToArray()));
    }

    private static IResult Me(ClaimsPrincipal principal) =>
        Results.Ok(new MeResponse(
            principal.FindFirstValue("sub")!,
            principal.FindFirstValue("username")!,
            principal.FindFirstValue("name") ?? "",
            principal.FindAll("role").Select(c => c.Value).ToArray()));

    private static IResult InvalidCredentials() =>
        Results.Problem(title: "Invalid username or password.", statusCode: StatusCodes.Status401Unauthorized);
}
