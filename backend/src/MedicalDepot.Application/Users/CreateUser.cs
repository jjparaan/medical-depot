using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Users;

public record CreateUserRequest(string Username, string FullName, string Password, string Role);

/// <summary>Creates a Staff or Investor account (the other roles are never assigned through the API).</summary>
public sealed class CreateUser(IIdentityService identity)
{
    private static readonly string[] AssignableRoles = [Roles.Staff, Roles.Investor];

    public async Task<Result<UserDto>> ExecuteAsync(CreateUserRequest request)
    {
        var errors = new ValidationErrors();
        var username = request.Username?.Trim() ?? "";
        var fullName = request.FullName?.Trim() ?? "";
        if (username.Length == 0) errors.Add("username", "Username is required.");
        if (fullName.Length == 0) errors.Add("fullName", "Full name is required.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("password", "Password is required.");
        if (!AssignableRoles.Contains(request.Role)) errors.Add("role", "Role must be Staff or Investor.");
        if (errors.Any) return errors;

        var outcome = await identity.CreateUserAsync(username, fullName, request.Password, request.Role);
        if (!outcome.Succeeded)
        {
            // The store's own rules: password rules are reported on the password, everything else on the username.
            foreach (var failure in outcome.Failures)
                errors.Add(failure.Code.StartsWith("Password") ? "password" : "username", failure.Description);
            return errors;
        }

        return new UserDto(outcome.User!.Id, username, fullName, [request.Role], IsActive: true, CanManage: true);
    }
}
