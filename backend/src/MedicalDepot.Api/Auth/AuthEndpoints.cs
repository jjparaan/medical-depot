using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Identity;

namespace MedicalDepot.Api.Auth;

public record LoginRequest(string Email, string Password);

public record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, string Id, string Email, string FullName, string[] Roles);

public record MeResponse(string Id, string Email, string FullName, string[] Roles);

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");
        group.MapPost("/login", Login).AllowAnonymous();
        group.MapGet("/me", Me).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> Login(LoginRequest request, UserManager<AppUser> users, TokenService tokens)
    {
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(request.Email)) errors.Add("email", "Email is required.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("password", "Password is required.");
        if (errors.Any) return errors.ToResult();

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || await users.IsLockedOutAsync(user)) return InvalidCredentials();

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            return InvalidCredentials();
        }

        await users.ResetAccessFailedCountAsync(user);
        var roles = await users.GetRolesAsync(user);
        var (token, expiresAt) = tokens.Create(user, roles);
        return Results.Ok(new LoginResponse(token, expiresAt, user.Id, user.Email!, user.FullName, roles.ToArray()));
    }

    private static IResult Me(ClaimsPrincipal principal) =>
        Results.Ok(new MeResponse(
            principal.FindFirstValue("sub")!,
            principal.FindFirstValue("email")!,
            principal.FindFirstValue("name") ?? "",
            principal.FindAll("role").Select(c => c.Value).ToArray()));

    private static IResult InvalidCredentials() =>
        Results.Problem(title: "Invalid email or password.", statusCode: StatusCodes.Status401Unauthorized);
}
