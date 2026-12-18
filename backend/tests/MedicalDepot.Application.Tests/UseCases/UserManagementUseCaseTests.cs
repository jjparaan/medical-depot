using Microsoft.Extensions.Logging.Abstractions;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Tests.UseCases;

public class UserManagementUseCaseTests
{
    private static readonly CurrentUser Owner = new("owner-id", "owner", "Owner", [Roles.Owner]);
    private static readonly CurrentUser Root = new("root-id", "root", "Root", [Roles.SuperAdmin]);

    private readonly FakeIdentityService _identity = new();
    private readonly FakePermissionStore _permissions = TestGrants.Defaults();

    public UserManagementUseCaseTests()
    {
        _identity.Users.Add((new UserAccount("owner-id", "owner", "Owner", [Roles.Owner]), "x"));
        _identity.Users.Add((new UserAccount("root-id", "root", "Root", [Roles.SuperAdmin]), "x"));
        _identity.Users.Add((new UserAccount("staff-id", "sam", "Sam Staff", [Roles.Staff]), "x"));
    }

    [Fact]
    public async Task The_list_tells_the_caller_which_accounts_it_may_manage()
    {
        var asOwner = (await new ListUsers(_identity, _permissions).ExecuteAsync(Owner)).Value.ToDictionary(u => u.Username, u => u.CanManage);
        var asRoot = (await new ListUsers(_identity, _permissions).ExecuteAsync(Root)).Value.ToDictionary(u => u.Username, u => u.CanManage);

        Assert.Equal(new Dictionary<string, bool> { ["owner"] = false, ["sam"] = true }, asOwner); // not yourself; no SuperAdmin shown
        Assert.Equal(new Dictionary<string, bool> { ["owner"] = true, ["root"] = false, ["sam"] = true }, asRoot);
    }

    [Fact]
    public async Task Staff_can_be_renamed_moved_to_investor_and_deactivated()
    {
        var result = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("staff-id", new UpdateUserRequest("  Samuel  ", Roles.Investor, false), Owner);

        Assert.True(result.IsSuccess);
        Assert.Equal("Samuel", result.Value.FullName);
        Assert.Equal([Roles.Investor], result.Value.Roles);
        Assert.False(result.Value.IsActive);
    }

    [Theory]
    [InlineData("", Roles.Staff, "fullName")]
    [InlineData("Sam", Roles.Owner, "role")]
    [InlineData("Sam", Roles.SuperAdmin, "role")]
    [InlineData("Sam", "", "role")]
    public async Task An_update_is_validated(string fullName, string role, string field)
    {
        var result = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("staff-id", new UpdateUserRequest(fullName, role, true), Owner);

        Assert.Equal(ResultKind.Invalid, result.Kind);
        Assert.Contains(field, result.Errors.ToDictionary().Keys);
        Assert.Equal(Roles.Staff, _identity.Users.Single(u => u.Account.Id == "staff-id").Account.Roles.Single());
    }

    [Fact]
    public async Task Nobody_manages_their_own_account()
    {
        var update = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("owner-id", new UpdateUserRequest("Owner", Roles.Owner, false), Owner);
        var reset = await new ResetUserPassword(_identity, _permissions, TestAudit.Log(), NullLogger<ResetUserPassword>.Instance).ExecuteAsync("owner-id", new ResetUserPasswordRequest("Passw0rd!"), Owner);

        Assert.Equal(ResultKind.Forbidden, update.Kind);
        Assert.Equal(ResultKind.Forbidden, reset.Kind);
        Assert.Empty(_identity.PasswordResets);
    }

    [Fact]
    public async Task An_owner_account_is_managed_only_by_a_superadmin_and_keeps_its_role()
    {
        _identity.Users.Add((new UserAccount("owner2-id", "owner2", "Second Owner", [Roles.Owner]), "x"));

        var byOwner = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("owner2-id", new UpdateUserRequest("Second", Roles.Owner, false), Owner);
        var demote = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("owner2-id", new UpdateUserRequest("Second", Roles.Staff, true), Root);
        var rename = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("owner2-id", new UpdateUserRequest("Second", Roles.Owner, false), Root);

        Assert.Equal(ResultKind.Forbidden, byOwner.Kind);
        Assert.Equal(ResultKind.Invalid, demote.Kind);
        Assert.True(rename.IsSuccess);
        Assert.False(rename.Value.IsActive);
    }

    [Fact]
    public async Task A_superadmin_account_is_invisible_to_the_owner_and_never_changed()
    {
        var byOwner = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("root-id", new UpdateUserRequest("Root", Roles.Staff, false), Owner);
        var byRoot = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("root-id", new UpdateUserRequest("Root", Roles.Staff, false), Root);

        Assert.Equal(ResultKind.NotFound, byOwner.Kind);
        Assert.Equal(ResultKind.Forbidden, byRoot.Kind);
    }

    [Fact]
    public async Task An_unknown_account_is_not_found()
    {
        var update = await new UpdateUser(_identity, _permissions, TestAudit.Log(), NullLogger<UpdateUser>.Instance).ExecuteAsync("nope", new UpdateUserRequest("X", Roles.Staff, true), Owner);
        var reset = await new ResetUserPassword(_identity, _permissions, TestAudit.Log(), NullLogger<ResetUserPassword>.Instance).ExecuteAsync("nope", new ResetUserPasswordRequest("Passw0rd!"), Owner);

        Assert.Equal(ResultKind.NotFound, update.Kind);
        Assert.Equal(ResultKind.NotFound, reset.Kind);
    }

    [Fact]
    public async Task A_password_reset_goes_to_the_store_and_reports_its_rules_on_the_new_password()
    {
        var ok = await new ResetUserPassword(_identity, _permissions, TestAudit.Log(), NullLogger<ResetUserPassword>.Instance).ExecuteAsync("staff-id", new ResetUserPasswordRequest("Passw0rd!"), Owner);
        _identity.NextResetFailures.Add(new IdentityFailure("PasswordTooShort", "Too short."));
        var weak = await new ResetUserPassword(_identity, _permissions, TestAudit.Log(), NullLogger<ResetUserPassword>.Instance).ExecuteAsync("staff-id", new ResetUserPasswordRequest("x"), Owner);
        var empty = await new ResetUserPassword(_identity, _permissions, TestAudit.Log(), NullLogger<ResetUserPassword>.Instance).ExecuteAsync("staff-id", new ResetUserPasswordRequest(""), Owner);

        Assert.True(ok.IsSuccess);
        Assert.Equal([("staff-id", "Passw0rd!")], _identity.PasswordResets);
        Assert.Equal(["Too short."], weak.Errors.ToDictionary()["newPassword"]);
        Assert.Equal(["Password is required."], empty.Errors.ToDictionary()["newPassword"]);
    }

    private void Lock(string id)
    {
        var index = _identity.Users.FindIndex(u => u.Account.Id == id);
        _identity.Users[index] = (_identity.Users[index].Account with { IsLockedOut = true }, _identity.Users[index].Password);
    }

    [Fact]
    public async Task Only_a_superadmin_sees_the_unlock_right_and_can_unlock()
    {
        Lock("staff-id");

        var asOwner = (await new ListUsers(_identity, _permissions).ExecuteAsync(Owner)).Value.Single(u => u.Username == "sam");
        var asRoot = (await new ListUsers(_identity, _permissions).ExecuteAsync(Root)).Value.Single(u => u.Username == "sam");
        var refused = await new UnlockUser(_identity, _permissions, TestAudit.Log(), NullLogger<UnlockUser>.Instance).ExecuteAsync("staff-id", Owner);
        var unlocked = await new UnlockUser(_identity, _permissions, TestAudit.Log(), NullLogger<UnlockUser>.Instance).ExecuteAsync("staff-id", Root);

        Assert.True(asOwner.IsLocked);
        Assert.False(asOwner.CanUnlock);
        Assert.True(asRoot.CanUnlock);
        Assert.Equal(ResultKind.Forbidden, refused.Kind);
        Assert.Equal("Only a SuperAdmin can unlock accounts.", refused.Message);
        Assert.True(unlocked.IsSuccess);
        Assert.False(unlocked.Value.IsLocked);
        Assert.False(_identity.Users.Single(u => u.Account.Id == "staff-id").Account.IsLockedOut);
    }

    [Fact]
    public async Task Unlocking_an_unknown_account_is_not_found_and_a_superadmin_cannot_unlock_themselves()
    {
        var unknown = await new UnlockUser(_identity, _permissions, TestAudit.Log(), NullLogger<UnlockUser>.Instance).ExecuteAsync("nope", Root);
        var self = await new UnlockUser(_identity, _permissions, TestAudit.Log(), NullLogger<UnlockUser>.Instance).ExecuteAsync("root-id", Root);

        Assert.Equal(ResultKind.NotFound, unknown.Kind);
        Assert.Equal(ResultKind.Forbidden, self.Kind);
    }

    [Fact]
    public async Task A_superadmin_account_is_not_found_for_an_owner_trying_to_unlock_it()
    {
        Lock("root-id");

        var result = await new UnlockUser(_identity, _permissions, TestAudit.Log(), NullLogger<UnlockUser>.Instance).ExecuteAsync("root-id", Owner);

        Assert.Equal(ResultKind.NotFound, result.Kind);
    }
}
