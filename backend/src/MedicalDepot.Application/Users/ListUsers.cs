using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Users;

public record UserDto(string Id, string Username, string FullName, string[] Roles);

/// <summary>
/// Every account with its roles. SuperAdmin accounts are listed only to a SuperAdmin: whoever holds the Users module
/// (the Owner) cannot see that they exist.
/// </summary>
public sealed class ListUsers(IIdentityService identity)
{
    public async Task<Result<List<UserDto>>> ExecuteAsync(CurrentUser caller)
    {
        var seesSuperAdmins = caller.Roles.Contains(Roles.SuperAdmin);
        var result = new List<UserDto>();
        foreach (var user in await identity.ListUsersAsync())
        {
            if (!seesSuperAdmins && user.Roles.Contains(Roles.SuperAdmin)) continue;
            result.Add(new UserDto(user.Id, user.Username, user.FullName, user.Roles));
        }
        return result;
    }
}
