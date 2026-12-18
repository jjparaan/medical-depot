using Microsoft.Extensions.Logging.Abstractions;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Tests.UseCases;

/// <summary>A Users-module holder manages an account on a custom role only within their own access.</summary>
public class UserEscalationTests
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

    public UserEscalationTests()
    {
        _identity.RoleNames.AddRange(["Clerk", "Helper", "Boss", "Nobody"]);
        _identity.Users.Add((new UserAccount("clerk-id", "clerk", "Clerk", ["Clerk"]), "x"));
        _identity.Users.Add((new UserAccount("owner-id", "owner", "Owner", [Roles.Owner]), "x"));
        _identity.Users.Add((new UserAccount("root-id", "root", "Root", [Roles.SuperAdmin]), "x"));
        _identity.Users.Add((new UserAccount("helper-id", "helen", "Helen Helper", ["Helper"]), "x"));
        _identity.Users.Add((new UserAccount("boss-id", "bob", "Bob Boss", ["Boss"]), "x"));
        _identity.Users.Add((new UserAccount("nobody-id", "nia", "Nia Nobody", ["Nobody"]), "x"));
        _identity.Users.Add((new UserAccount("staff-id", "sam", "Sam Staff", [Roles.Staff]), "x"));
        _identity.Users.Add((new UserAccount("investor-id", "ivy", "Ivy Investor", [Roles.Investor]), "x"));
    }

    private async Task<Dictionary<string, bool>> CanManageAsync(CurrentUser caller) =>
        (await new ListUsers(_identity, _permissions).ExecuteAsync(caller)).Value.ToDictionary(u => u.Username, u => u.CanManage);

    [Fact]
    public async Task A_users_holder_manages_custom_roles_inside_their_own_access_only()
    {
        var asClerk = await CanManageAsync(Clerk);

        Assert.True(asClerk["helen"]);   // products is one of the clerk's modules
        Assert.True(asClerk["nia"]);     // a role with no modules is always inside
        Assert.False(asClerk["bob"]);    // reports is not a clerk module
        Assert.True(asClerk["sam"]);     // built-in Staff and Investor are unchanged
        Assert.True(asClerk["ivy"]);
        Assert.False(asClerk["owner"]);  // Owner stays SuperAdmin-only
        Assert.False(asClerk["clerk"]);  // yourself
    }

    [Fact]
    public async Task The_owner_holds_every_module_those_roles_use_and_a_superadmin_is_unrestricted()
    {
        var asOwner = await CanManageAsync(Owner);
        var asRoot = await CanManageAsync(Root);

        Assert.True(asOwner["bob"]);
        Assert.True(asOwner["helen"]);
        Assert.True(asRoot["bob"]);
    }

    [Fact]
    public async Task Editing_or_resetting_an_account_beyond_your_access_is_forbidden_with_a_reason()
    {
        var update = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("boss-id", new UpdateUserRequest("Bob", "Boss", false), Clerk);
        var reset = await new ResetUserPassword(_identity, _permissions, TestAudit.Log(), NullLogger<ResetUserPassword>.Instance).ExecuteAsync("boss-id", new ResetUserPasswordRequest("Passw0rd!"), Clerk);

        Assert.Equal(ResultKind.Forbidden, update.Kind);
        Assert.Equal("That account has more access than you.", update.Message);
        Assert.Equal(ResultKind.Forbidden, reset.Kind);
        Assert.Empty(_identity.PasswordResets);
    }

    [Fact]
    public async Task The_account_beyond_your_access_stays_visible_in_the_list()
    {
        var users = (await new ListUsers(_identity, _permissions).ExecuteAsync(Clerk)).Value;

        Assert.Contains(users, u => u.Username == "bob");
    }
}
