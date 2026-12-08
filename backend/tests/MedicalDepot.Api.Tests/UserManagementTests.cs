using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MedicalDepot.Api.Tests;

/// <summary>Editing accounts: name, role, deactivation and password reset, and what each does to the person's sign-in.</summary>
public class UserManagementTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private sealed record Session(HttpClient Client, string Username, string AccessToken);

    private async Task<Session?> SignInAsync(string username, string password = ApiFactory.Password)
    {
        var client = factory.CreateClient();
        var response = await client.PostJsonAsync("/api/auth/login", new { username, password });
        if (response.StatusCode != HttpStatusCode.OK) return null;
        var login = await response.ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return new Session(client, username, login.AccessToken);
    }

    private async Task<(Session Person, string Id)> NewPersonAsync(HttpClient admin, string role = Roles.Staff)
    {
        var username = await factory.CreateUserAsync(role);
        var person = (await SignInAsync(username))!;
        var list = await (await admin.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>();
        return (person, list.Single(u => u.Username == username).Id);
    }

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient admin, string id, string fullName, string role, bool isActive) =>
        admin.PutJsonAsync($"/api/admin/users/{id}", new UpdateUserRequest(fullName, role, isActive));

    private static Task<HttpResponseMessage> ResetAsync(HttpClient admin, string id, string newPassword) =>
        admin.PostJsonAsync($"/api/admin/users/{id}/password", new ResetUserPasswordRequest(newPassword));

    [Fact]
    public async Task The_list_shows_status_and_which_accounts_the_caller_can_manage()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (_, staffId) = await NewPersonAsync(owner);

        var users = await (await owner.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>();

        var staff = users.Single(u => u.Id == staffId);
        Assert.True(staff.IsActive);
        Assert.True(staff.CanManage);
        Assert.False(users.Single(u => u.Username == ApiFactory.OwnerUsername).CanManage); // yourself
        Assert.DoesNotContain(users, u => u.Roles.Contains(Roles.SuperAdmin));
    }

    [Fact]
    public async Task The_name_and_role_can_be_changed_and_the_persons_session_ends_when_the_role_changes()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (person, id) = await NewPersonAsync(owner, Roles.Staff);
        Assert.Equal(HttpStatusCode.OK, (await person.Client.GetAsync("/api/admin/products")).StatusCode);

        var response = await UpdateAsync(owner, id, "  Renamed Person ", Roles.Investor, true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsAsync<UserDto>();
        Assert.Equal("Renamed Person", updated.FullName);
        Assert.Equal(new[] { Roles.Investor }, updated.Roles);
        // The old token still has the Staff role and the old stamp: it is refused, and a new sign-in gets the new role.
        Assert.Equal(HttpStatusCode.Unauthorized, (await person.Client.GetAsync("/api/admin/products")).StatusCode);
        var again = (await SignInAsync(person.Username))!;
        Assert.Equal(HttpStatusCode.OK, (await again.Client.GetAsync("/api/admin/dashboard/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await again.Client.GetAsync("/api/admin/products")).StatusCode);
    }

    [Fact]
    public async Task Renaming_without_changing_the_role_or_status_keeps_the_session()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (person, id) = await NewPersonAsync(owner);

        Assert.Equal(HttpStatusCode.OK, (await UpdateAsync(owner, id, "Only A New Name", Roles.Staff, true)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await person.Client.GetAsync("/api/admin/products")).StatusCode);
    }

    [Fact]
    public async Task A_deactivated_account_is_signed_out_at_once_cannot_sign_in_and_can_be_reactivated()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (person, id) = await NewPersonAsync(owner);

        var off = await UpdateAsync(owner, id, "Test Staff", Roles.Staff, false);

        Assert.False((await off.ReadAsAsync<UserDto>()).IsActive);
        Assert.Equal(HttpStatusCode.Unauthorized, (await person.Client.GetAsync("/api/admin/products")).StatusCode);
        var refused = await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new { username = person.Username, password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode); // the same answer as for a wrong password
        var listed = (await (await owner.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>()).Single(u => u.Id == id);
        Assert.False(listed.IsActive);

        await UpdateAsync(owner, id, "Test Staff", Roles.Staff, true);

        Assert.NotNull(await SignInAsync(person.Username));
    }

    [Fact]
    public async Task A_password_reset_ends_the_old_session_and_the_old_password()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (person, id) = await NewPersonAsync(owner);

        var response = await ResetAsync(owner, id, "Brand-new-1!");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await person.Client.GetAsync("/api/admin/products")).StatusCode);
        Assert.Null(await SignInAsync(person.Username, ApiFactory.Password));
        Assert.NotNull(await SignInAsync(person.Username, "Brand-new-1!"));
    }

    private async Task<UserDto> ListedAsync(HttpClient admin, string id) =>
        (await (await admin.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>()).Single(u => u.Id == id);

    [Fact]
    public async Task Three_wrong_passwords_in_a_row_lock_the_account_even_for_the_right_password()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (person, id) = await NewPersonAsync(owner);

        await SignInAsync(person.Username, "wrong-password");
        await SignInAsync(person.Username, "wrong-password");
        Assert.False((await ListedAsync(owner, id)).IsLocked); // two is not enough

        await SignInAsync(person.Username, "wrong-password");

        Assert.True((await ListedAsync(owner, id)).IsLocked);
        Assert.Null(await SignInAsync(person.Username, ApiFactory.Password));
    }

    [Fact]
    public async Task A_good_sign_in_starts_the_count_again()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (person, id) = await NewPersonAsync(owner);

        await SignInAsync(person.Username, "wrong-password");
        await SignInAsync(person.Username, "wrong-password");
        Assert.NotNull(await SignInAsync(person.Username)); // resets the count
        await SignInAsync(person.Username, "wrong-password");
        await SignInAsync(person.Username, "wrong-password");

        Assert.False((await ListedAsync(owner, id)).IsLocked);
        Assert.NotNull(await SignInAsync(person.Username));
    }

    [Fact]
    public async Task Only_a_superadmin_can_unlock_a_locked_account_and_a_password_reset_does_not()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var (person, id) = await NewPersonAsync(owner);
        for (var i = 0; i < 3; i++) await SignInAsync(person.Username, "wrong-password");

        var asOwner = await ListedAsync(owner, id);
        var asRoot = await ListedAsync(root, id);
        Assert.True(asOwner.IsLocked);
        Assert.False(asOwner.CanUnlock);
        Assert.True(asRoot.CanUnlock);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsync($"/api/admin/users/{id}/unlock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(owner, id, "Brand-new-1!")).StatusCode);
        Assert.Null(await SignInAsync(person.Username, "Brand-new-1!")); // still locked

        var unlocked = await root.PostAsync($"/api/admin/users/{id}/unlock", null);

        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
        Assert.False((await unlocked.ReadAsAsync<UserDto>()).IsLocked);
        Assert.NotNull(await SignInAsync(person.Username, "Brand-new-1!"));
        // The failed-attempt count was cleared too: two more wrong passwords do not lock it again.
        await SignInAsync(person.Username, "wrong-password");
        await SignInAsync(person.Username, "wrong-password");
        Assert.NotNull(await SignInAsync(person.Username, "Brand-new-1!"));
    }

    [Fact]
    public async Task A_locked_superadmin_unlocks_itself_after_a_while_because_nobody_can_unlock_it()
    {
        var username = await factory.CreateUserAsync(Roles.SuperAdmin);
        for (var i = 0; i < 3; i++) await SignInAsync(username, "wrong-password");

        using var scope = factory.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var end = (await manager.FindByNameAsync(username))!.LockoutEnd!.Value;

        Assert.True(end > DateTimeOffset.UtcNow);
        Assert.True(end < DateTimeOffset.UtcNow.AddHours(1)); // minutes, not the indefinite lock other accounts get
        Assert.Null(await SignInAsync(username));
    }

    [Fact]
    public async Task Unlocking_needs_the_users_permission_and_an_existing_account_and_not_yourself()
    {
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var staff = await factory.ClientAsync(Roles.Staff);
        var rootId = (await (await root.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>()).Id;

        Assert.Equal(HttpStatusCode.NotFound, (await root.PostAsync("/api/admin/users/no-such-id/unlock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await root.PostAsync($"/api/admin/users/{rootId}/unlock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync("/api/admin/users/no-such-id/unlock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsync("/api/admin/users/x/unlock", null)).StatusCode);
    }

    [Fact]
    public async Task A_refused_new_password_leaves_the_account_untouched()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (person, id) = await NewPersonAsync(owner);

        var weak = await ResetAsync(owner, id, "short");
        var empty = await ResetAsync(owner, id, "");

        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Contains("\"newPassword\"", await weak.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await person.Client.GetAsync("/api/admin/products")).StatusCode); // session kept
        Assert.NotNull(await SignInAsync(person.Username, ApiFactory.Password)); // old password still works
    }

    [Fact]
    public async Task Updates_are_validated_and_the_owner_role_is_not_assignable()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (_, id) = await NewPersonAsync(owner);

        foreach (var (name, role, field) in new[] { ("", Roles.Staff, "fullName"), ("Sam", Roles.Owner, "role"), ("Sam", Roles.SuperAdmin, "role") })
        {
            var response = await UpdateAsync(owner, id, name, role, true);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Nobody_can_change_their_own_account_here()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var me = await (await owner.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>();

        Assert.Equal(HttpStatusCode.Forbidden, (await UpdateAsync(owner, me.Id, "Me", Roles.Owner, false)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ResetAsync(owner, me.Id, "Brand-new-1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task The_owner_cannot_see_or_change_a_superadmin_and_a_superadmin_cannot_be_changed_by_anyone()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var rootId = (await (await root.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>()).Id;

        Assert.Equal(HttpStatusCode.NotFound, (await UpdateAsync(owner, rootId, "Root", Roles.Staff, false)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ResetAsync(owner, rootId, "Brand-new-1!")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UpdateAsync(root, rootId, "Root", Roles.Staff, false)).StatusCode);
    }

    [Fact]
    public async Task An_owner_account_is_managed_by_a_superadmin_only_and_keeps_its_role()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var secondOwner = await factory.CreateUserAsync(Roles.Owner);
        var id = (await (await root.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>()).Single(u => u.Username == secondOwner).Id;

        Assert.Equal(HttpStatusCode.Forbidden, (await UpdateAsync(owner, id, "Second", Roles.Owner, false)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UpdateAsync(root, id, "Second", Roles.Staff, true)).StatusCode);
        var renamed = await UpdateAsync(root, id, "Second Owner", Roles.Owner, true);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var listed = (await (await owner.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>()).Single(u => u.Id == id);
        Assert.False(listed.CanManage);
    }

    [Fact]
    public async Task An_unknown_account_is_not_found_and_the_endpoints_need_the_users_permission()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var staff = await factory.ClientAsync(Roles.Staff);

        Assert.Equal(HttpStatusCode.NotFound, (await UpdateAsync(owner, "no-such-id", "X", Roles.Staff, true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ResetAsync(owner, "no-such-id", "Brand-new-1!")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UpdateAsync(staff, "no-such-id", "X", Roles.Staff, true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ResetAsync(staff, "no-such-id", "Brand-new-1!")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await UpdateAsync(factory.CreateClient(), "x", "X", Roles.Staff, true)).StatusCode);
    }

    [Fact]
    public async Task A_correctly_signed_token_without_the_session_stamp_is_refused()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (_, id) = await NewPersonAsync(owner);

        // What a token issued before the stamp check existed looks like: valid signature, no "stamp" claim.
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "medical-depot-tests",
            Audience = "medical-depot-tests",
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-only-signing-key-0123456789-abcdefghij")),
                SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object> { ["sub"] = id, ["username"] = "x", ["name"] = "x", ["role"] = new[] { Roles.Staff } },
        });
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/products")).StatusCode);
    }
}
