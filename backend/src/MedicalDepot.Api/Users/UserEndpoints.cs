using System.Security.Claims;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Users;

public record CreateUserRequest(string Username, string FullName, string Password, string Role);

public record UserDto(string Id, string Username, string FullName, string[] Roles);

public static class UserEndpoints
{
    private static readonly string[] AssignableRoles = [Roles.Staff, Roles.Investor];

    public static IEndpointRouteBuilder MapUsers(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/users").RequirePermission(Permissions.Users);
        group.MapGet("/", List);
        group.MapPost("/", Create);
        return app;
    }

    // One role lookup per user is fine: a shop has tens of accounts, not thousands.
    // SuperAdmin accounts are listed only to a SuperAdmin: whoever holds the Users module (the Owner) cannot see that they exist.
    private static async Task<IResult> List(UserManager<AppUser> users, ClaimsPrincipal caller)
    {
        var seesSuperAdmins = caller.FindAll("role").Any(c => c.Value == Roles.SuperAdmin);
        var all = await users.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync();
        var result = new List<UserDto>();
        foreach (var user in all)
        {
            var roles = await users.GetRolesAsync(user);
            if (!seesSuperAdmins && roles.Contains(Roles.SuperAdmin)) continue;
            result.Add(new UserDto(user.Id, user.UserName!, user.FullName, roles.ToArray()));
        }
        return Results.Ok(result);
    }

    private static async Task<IResult> Create(CreateUserRequest request, UserManager<AppUser> users)
    {
        var errors = new ValidationErrors();
        var username = request.Username?.Trim() ?? "";
        var fullName = request.FullName?.Trim() ?? "";
        if (username.Length == 0) errors.Add("username", "Username is required.");
        if (fullName.Length == 0) errors.Add("fullName", "Full name is required.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("password", "Password is required.");
        if (!AssignableRoles.Contains(request.Role)) errors.Add("role", "Role must be Staff or Investor.");
        if (errors.Any) return errors.ToResult();

        var user = new AppUser { UserName = username, FullName = fullName };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                errors.Add(error.Code.StartsWith("Password") ? "password" : "username", error.Description);
            return errors.ToResult();
        }

        await users.AddToRoleAsync(user, request.Role);
        return Results.Created($"/api/admin/users/{user.Id}", new UserDto(user.Id, username, fullName, [request.Role]));
    }
}
