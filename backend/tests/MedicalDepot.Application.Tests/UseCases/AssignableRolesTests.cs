using Microsoft.Extensions.Logging.Abstractions;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Tests.UseCases;

public class AssignableRolesTests
{
    private static readonly CurrentUser Clerk = new("clerk-id", "clerk", "Clerk", ["Clerk"]);
    private static readonly CurrentUser Owner = new("owner-id", "owner", "Owner", [Roles.Owner]);
    private static readonly CurrentUser Root = new("root-id", "root", "Root", [Roles.SuperAdmin]);

    private readonly FakeIdentityService _identity = new();
    private readonly FakePermissionStore _permissions = TestGrants.Defaults(new()
    {
        ["Clerk"] = [Permissions.Products, Permissions.Users],
        ["Helper"] = [Permissions.Products],
        ["Boss"] = [Permissions.Products, Permissions.Reports],
        ["Nobody"] = [],
    });

    public AssignableRolesTests()
    {
        _identity.RoleNames.AddRange(["Clerk", "Helper", "Boss", "Nobody"]);
        _identity.Users.Add((new UserAccount("staff-id", "sam", "Sam Staff", [Roles.Staff]), "x"));
    }

    private async Task<string[]> ListAsync(CurrentUser caller) =>
        (await new GetAssignableRoles(_identity, _permissions).ExecuteAsync(caller)).Value;

    [Fact]
    public async Task A_clerk_may_give_staff_investor_and_the_custom_roles_inside_their_access()
    {
        Assert.Equal([Roles.Staff, Roles.Investor, "Clerk", "Helper", "Nobody"], await ListAsync(Clerk));
    }

    [Fact]
    public async Task The_owner_may_give_every_custom_role_those_modules_allow_and_a_superadmin_every_one()
    {
        Assert.Equal([Roles.Staff, Roles.Investor, "Boss", "Clerk", "Helper", "Nobody"], await ListAsync(Owner));
        Assert.Equal([Roles.Staff, Roles.Investor, "Boss", "Clerk", "Helper", "Nobody"], await ListAsync(Root));
    }

    [Theory]
    [InlineData("Boss")]
    [InlineData("Owner")]
    [InlineData("SuperAdmin")]
    [InlineData("NoSuchRole")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Creating_an_account_with_a_role_outside_the_list_is_refused(string? role)
    {
        var result = await new CreateUser(_identity, _permissions, TestAudit.Log(), NullLogger<CreateUser>.Instance)
            .ExecuteAsync(new CreateUserRequest("new", "New User", "Passw0rd!", role!), Clerk);

        Assert.Equal(["That role is not available to you."], result.Errors.ToDictionary()["role"]);
        Assert.Single(_identity.Users); // only Sam
    }

    [Fact]
    public async Task Creating_an_account_with_a_custom_role_inside_the_access_works()
    {
        var result = await new CreateUser(_identity, _permissions, TestAudit.Log(), NullLogger<CreateUser>.Instance)
            .ExecuteAsync(new CreateUserRequest("hal", "Hal Helper", "Passw0rd!", "Helper"), Clerk);

        Assert.True(result.IsSuccess);
        Assert.Equal(["Helper"], result.Value.Roles);
    }

    [Fact]
    public async Task Moving_an_account_to_a_role_outside_the_list_is_refused_and_inside_it_works()
    {
        var refused = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("staff-id", new UpdateUserRequest("Sam", "Boss", true), Clerk);
        var allowed = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("staff-id", new UpdateUserRequest("Sam", "Helper", true), Clerk);

        Assert.Equal(ResultKind.Invalid, refused.Kind);
        Assert.Equal(["That role is not available to you."], refused.Errors.ToDictionary()["role"]);
        Assert.True(allowed.IsSuccess);
        Assert.Equal(["Helper"], allowed.Value.Roles);
    }
}
