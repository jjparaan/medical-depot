using System.Net;
using System.Text.Json;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Rbac;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// The audit entries that account, role and sign-in actions write: the exact code, summary, target, actor and changes, and
/// that a refused action leaves nothing behind. The class shares one database (and every sign-in of a helper client writes an
/// entry), so a test narrows to its own entries by target id or by the attempted username, or compares counts of an area
/// before and after (tests in a class run one at a time).
/// </summary>
public class AuditUsersRolesSignInTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string UsersUrl = "/api/admin/users";
    private const string NewPassword = "Brand-new-1!";

    private static string NewUsername() => "audit-" + Guid.NewGuid().ToString("N")[..12];

    private Task<List<AuditEntry>> EntriesForAsync(string area, string targetId) =>
        factory.WithDbAsync(db => db.AuditEntries.AsNoTracking()
            .Where(a => a.Area == area && a.TargetId == targetId).OrderBy(a => a.At).ToListAsync());

    private Task<int> CountAsync(string area) =>
        factory.WithDbAsync(db => db.AuditEntries.CountAsync(a => a.Area == area));

    private Task<List<AuditEntry>> SignInEntriesAsync(string username) =>
        factory.WithDbAsync(db => db.AuditEntries.AsNoTracking()
            .Where(a => a.Area == AuditAreas.SignIn && a.Username == username).OrderBy(a => a.At).ToListAsync());

    private static async Task<MeResponse> MeAsync(HttpClient client) =>
        await (await client.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>();

    private static void AssertActor(AuditEntry entry, MeResponse me)
    {
        Assert.Equal(me.Id, entry.ActorId);
        Assert.Equal(string.IsNullOrEmpty(me.FullName) ? me.Username : me.FullName, entry.ActorName);
    }

    private static void AssertChange(AuditChange change, string field, string? before, string? after) =>
        Assert.Equal((field, before, after), (change.Field, change.Before, change.After));

    private static async Task<UserDto> CreateAccountAsync(HttpClient admin, string? username = null, string role = Roles.Staff)
    {
        var response = await admin.PostJsonAsync(UsersUrl,
            new CreateUserRequest(username ?? NewUsername(), "Audit Person", ApiFactory.Password, role));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<UserDto>();
    }

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient admin, string id, string fullName, string role, bool isActive) =>
        admin.PutJsonAsync($"{UsersUrl}/{id}", new UpdateUserRequest(fullName, role, isActive));

    private static Task<HttpResponseMessage> ResetAsync(HttpClient admin, string id, string password) =>
        admin.PostJsonAsync($"{UsersUrl}/{id}/password", new ResetUserPasswordRequest(password));

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string username, string password) =>
        client.PostJsonAsync("/api/auth/login", new { username, password });

    private static string NewRoleName() => "Role" + Guid.NewGuid().ToString("N")[..8];

    // ---- accounts ----

    [Fact]
    public async Task Creating_an_account_writes_one_entry_by_the_caller()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var me = await MeAsync(owner);
        var username = NewUsername();

        var created = await CreateAccountAsync(owner, $"  {username} ", Roles.Investor);

        var entry = Assert.Single(await EntriesForAsync(AuditAreas.Users, created.Id));
        Assert.Equal((AuditAreas.Users, "user.created"), (entry.Area, entry.Action));
        Assert.Equal($"Created account {username} (Investor)", entry.Summary);
        Assert.Equal(("User", created.Id, username), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Empty(entry.Changes);
        AssertActor(entry, me);
        Assert.True(entry.At > DateTimeOffset.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task A_refused_account_creation_records_nothing()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var existing = await CreateAccountAsync(owner);
        var before = await CountAsync(AuditAreas.Users);

        var duplicate = await owner.PostJsonAsync(UsersUrl,
            new CreateUserRequest(existing.Username.ToUpperInvariant(), "Dup", ApiFactory.Password, Roles.Staff));
        var weak = await owner.PostJsonAsync(UsersUrl, new CreateUserRequest(NewUsername(), "Weak", "x", Roles.Staff));
        var badRole = await owner.PostJsonAsync(UsersUrl, new CreateUserRequest(NewUsername(), "Bad", ApiFactory.Password, Roles.SuperAdmin));
        var blank = await owner.PostJsonAsync(UsersUrl, new CreateUserRequest("", "", "", Roles.Staff));
        var forbidden = await (await factory.ClientAsync(Roles.Staff)).PostJsonAsync(UsersUrl,
            new CreateUserRequest(NewUsername(), "Nope", ApiFactory.Password, Roles.Staff));

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Users));
    }

    [Fact]
    public async Task Editing_the_name_role_and_active_flag_records_all_three_changes()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var me = await MeAsync(owner);
        var account = await CreateAccountAsync(owner);

        var response = await UpdateAsync(owner, account.Id, "  Renamed Person ", Roles.Investor, false);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(AuditAreas.Users, account.Id), e => e.Action == "user.updated");
        Assert.Equal($"Edited account {account.Username}", entry.Summary);
        Assert.Equal(("User", account.Id, account.Username), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Collection(entry.Changes,
            c => AssertChange(c, "Full name", "Audit Person", "Renamed Person"),
            c => AssertChange(c, "Role", Roles.Staff, Roles.Investor),
            c => AssertChange(c, "Active", "Yes", "No"));
        AssertActor(entry, me);
    }

    [Fact]
    public async Task Editing_only_the_name_records_only_that_change()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var account = await CreateAccountAsync(owner);

        await UpdateAsync(owner, account.Id, "Only The Name", Roles.Staff, true);
        await UpdateAsync(owner, account.Id, "Only The Name", Roles.Staff, false);

        var entries = (await EntriesForAsync(AuditAreas.Users, account.Id)).Where(e => e.Action == "user.updated").ToList();
        Assert.Equal(2, entries.Count);
        Assert.Collection(entries[0].Changes, c => AssertChange(c, "Full name", "Audit Person", "Only The Name"));
        Assert.Collection(entries[1].Changes, c => AssertChange(c, "Active", "Yes", "No"));
    }

    [Fact]
    public async Task An_edit_that_changes_nothing_and_a_refused_edit_record_nothing()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var account = await CreateAccountAsync(owner);
        var before = await CountAsync(AuditAreas.Users);
        var users = await (await owner.GetAsync(UsersUrl)).ReadAsAsync<List<UserDto>>();
        var ownerId = users.Single(u => u.Username == ApiFactory.OwnerUsername).Id;

        var same = await UpdateAsync(owner, account.Id, " Audit Person ", Roles.Staff, true);
        var self = await UpdateAsync(owner, ownerId, "Me", Roles.Owner, true);
        var unknown = await UpdateAsync(owner, Guid.NewGuid().ToString(), "Ghost", Roles.Staff, true);
        var badRole = await UpdateAsync(owner, account.Id, "Audit Person", Roles.SuperAdmin, true);
        var blankName = await UpdateAsync(owner, account.Id, " ", Roles.Staff, true);
        var forbidden = await UpdateAsync(await factory.ClientAsync(Roles.Staff), account.Id, "Nope", Roles.Staff, true);

        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blankName.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Users));
    }

    [Fact]
    public async Task Resetting_a_password_records_who_did_it_and_never_the_password()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var me = await MeAsync(owner);
        var account = await CreateAccountAsync(owner);

        var response = await ResetAsync(owner, account.Id, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(AuditAreas.Users, account.Id), e => e.Action == "user.password_reset");
        Assert.Equal($"Reset the password of {account.Username}", entry.Summary);
        Assert.Equal(("User", account.Id, account.Username), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Empty(entry.Changes);
        AssertActor(entry, me);
    }

    [Fact]
    public async Task A_refused_password_reset_records_nothing()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var account = await CreateAccountAsync(owner);
        var ownerId = (await (await owner.GetAsync(UsersUrl)).ReadAsAsync<List<UserDto>>()).Single(u => u.Username == ApiFactory.OwnerUsername).Id;
        var before = await CountAsync(AuditAreas.Users);

        var weak = await ResetAsync(owner, account.Id, "x");
        var empty = await ResetAsync(owner, account.Id, "");
        var self = await ResetAsync(owner, ownerId, NewPassword);
        var unknown = await ResetAsync(owner, Guid.NewGuid().ToString(), NewPassword);
        var forbidden = await ResetAsync(await factory.ClientAsync(Roles.Staff), account.Id, NewPassword);

        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Users));
    }

    [Fact]
    public async Task Unlocking_an_account_records_the_superadmin_as_the_actor()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var me = await MeAsync(root);
        var account = await CreateAccountAsync(owner);
        for (var i = 0; i < 3; i++) await LoginAsync(factory.CreateClient(), account.Username, "wrong-password");

        var response = await root.PostAsync($"{UsersUrl}/{account.Id}/unlock", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(AuditAreas.Users, account.Id), e => e.Action == "user.unlocked");
        Assert.Equal($"Unlocked account {account.Username}", entry.Summary);
        Assert.Equal(("User", account.Id, account.Username), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Empty(entry.Changes);
        AssertActor(entry, me);
    }

    [Fact]
    public async Task Unlocking_an_account_that_is_not_locked_changes_nothing_and_records_nothing()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var account = await CreateAccountAsync(owner);

        var response = await root.PostAsync($"{UsersUrl}/{account.Id}/unlock", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(await EntriesForAsync(AuditAreas.Users, account.Id), e => e.Action == "user.unlocked");
    }

    [Fact]
    public async Task A_refused_unlock_records_nothing()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var account = await CreateAccountAsync(owner);
        var before = await CountAsync(AuditAreas.Users);

        var byOwner = await owner.PostAsync($"{UsersUrl}/{account.Id}/unlock", null);
        var unknown = await root.PostAsync($"{UsersUrl}/{Guid.NewGuid()}/unlock", null);

        Assert.Equal(HttpStatusCode.Forbidden, byOwner.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Users));
    }

    // ---- roles ----

    [Fact]
    public async Task Creating_and_deleting_a_role_each_write_one_entry_by_the_superadmin()
    {
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var me = await MeAsync(root);
        var name = NewRoleName();

        var created = await root.PostJsonAsync(RolesApi.Url, new { name = $"  {name} " });
        var deleted = await root.DeleteAsync($"{RolesApi.Url}/{name}");

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        var entries = await EntriesForAsync(AuditAreas.Roles, name);
        Assert.Equal(["role.created", "role.deleted"], entries.Select(e => e.Action));
        Assert.Equal($"Created role {name}", entries[0].Summary);
        Assert.Equal($"Deleted role {name}", entries[1].Summary);
        foreach (var entry in entries)
        {
            Assert.Equal(AuditAreas.Roles, entry.Area);
            Assert.Equal(("Role", name, name), (entry.TargetType, entry.TargetId, entry.TargetLabel));
            Assert.Empty(entry.Changes);
            AssertActor(entry, me);
        }
    }

    [Fact]
    public async Task A_refused_role_create_or_delete_records_nothing()
    {
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var owner = await factory.ClientAsync(Roles.Owner);
        var inUse = await factory.CreateCustomRoleAsync();
        await CreateAccountAsync(owner, role: inUse);
        var before = await CountAsync(AuditAreas.Roles);

        var duplicate = await root.PostJsonAsync(RolesApi.Url, new { name = "owner" });
        var invalid = await root.PostJsonAsync(RolesApi.Url, new { name = "A" });
        var builtIn = await root.DeleteAsync($"{RolesApi.Url}/Staff");
        var unknown = await root.DeleteAsync($"{RolesApi.Url}/Nobody{Guid.NewGuid():N}");
        var busy = await root.DeleteAsync($"{RolesApi.Url}/{inUse}");
        var forbidden = await owner.PostJsonAsync(RolesApi.Url, new { name = NewRoleName() });

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, builtIn.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Roles));
    }

    [Fact]
    public async Task A_matrix_save_records_one_entry_per_changed_role_with_permission_labels()
    {
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var me = await MeAsync(root);
        var first = await factory.CreateCustomRoleAsync(null, Permissions.Products, Permissions.Inquiries);
        var second = await factory.CreateCustomRoleAsync();
        var unchanged = await factory.CreateCustomRoleAsync(null, Permissions.Reports);

        var response = await RolesApi.PutAsync(root,
            RolesApi.Item(first, Permissions.Sales, Permissions.Products),
            RolesApi.Item(second, Permissions.Dashboard, Permissions.Audit),
            RolesApi.Item(unchanged, Permissions.Reports));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var one = Assert.Single(await EntriesForAsync(AuditAreas.Roles, first));
        Assert.Equal((AuditAreas.Roles, "role.access_changed"), (one.Area, one.Action));
        Assert.Equal($"Changed access for {first}", one.Summary);
        Assert.Equal(("Role", first, first), (one.TargetType, one.TargetId, one.TargetLabel));
        Assert.Collection(one.Changes,
            c => AssertChange(c, "Inquiries", "Allowed", "Not allowed"),
            c => AssertChange(c, "Sales", "Not allowed", "Allowed"));
        AssertActor(one, me);

        var two = Assert.Single(await EntriesForAsync(AuditAreas.Roles, second));
        Assert.Equal($"Changed access for {second}", two.Summary);
        Assert.Collection(two.Changes,
            c => AssertChange(c, "Dashboard", "Not allowed", "Allowed"),
            c => AssertChange(c, "Audit log", "Not allowed", "Allowed"));
        AssertActor(two, me);

        Assert.Empty(await EntriesForAsync(AuditAreas.Roles, unchanged));
    }

    [Fact]
    public async Task A_matrix_save_that_changes_nothing_or_is_refused_records_nothing()
    {
        var root = await factory.ClientAsync(Roles.SuperAdmin);
        var role = await factory.CreateCustomRoleAsync(null, Permissions.Products);
        var before = await CountAsync(AuditAreas.Roles);

        var same = await RolesApi.PutAsync(root, RolesApi.Item(role, Permissions.Products));
        var reserved = await RolesApi.PutAsync(root, RolesApi.Item(role, Permissions.Dashboard, Permissions.Roles));
        var unknown = await RolesApi.PutAsync(root, RolesApi.Item(role, "nonsense"));
        var missing = await RolesApi.PutAsync(root, RolesApi.Item(role, Permissions.Sales), RolesApi.Item("Nobody" + Guid.NewGuid().ToString("N")));

        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, reserved.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Roles));
    }

    // ---- sign-ins ----

    [Fact]
    public async Task A_successful_sign_in_records_the_account_as_actor_with_username_and_ip()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var account = await CreateAccountAsync(owner);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestClientIpStartupFilter.Header, "203.0.113.7");

        var response = await LoginAsync(client, $"  {account.Username} ", ApiFactory.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await SignInEntriesAsync(account.Username));
        Assert.Equal((AuditAreas.SignIn, "auth.login"), (entry.Area, entry.Action));
        Assert.Equal("Signed in", entry.Summary);
        Assert.Equal((account.Id, "Audit Person"), (entry.ActorId, entry.ActorName));
        Assert.Equal("203.0.113.7", entry.IpAddress);
        Assert.True(entry.At > DateTimeOffset.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task Wrong_password_unknown_account_and_inactive_account_each_record_a_failed_sign_in_without_an_actor()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var wrong = await CreateAccountAsync(owner);
        var inactive = await CreateAccountAsync(owner);
        await UpdateAsync(owner, inactive.Id, "Audit Person", Roles.Staff, false);
        var ghost = NewUsername();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestClientIpStartupFilter.Header, "198.51.100.20");

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, wrong.Username, "wrong-password")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, ghost, ApiFactory.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, inactive.Username, ApiFactory.Password)).StatusCode);

        foreach (var username in new[] { wrong.Username, ghost, inactive.Username })
        {
            var entry = Assert.Single(await SignInEntriesAsync(username));
            Assert.Equal((AuditAreas.SignIn, "auth.login_failed"), (entry.Area, entry.Action));
            Assert.Equal($"Failed sign-in for \"{username}\"", entry.Summary);
            Assert.Null(entry.ActorId);
            Assert.Null(entry.ActorName);
            Assert.Equal("198.51.100.20", entry.IpAddress);
        }
    }

    [Fact]
    public async Task A_failed_sign_in_is_never_blamed_on_the_signed_in_caller_who_sent_it()
    {
        // The SPA sends the stored bearer token with every request, login included: a signed-in Owner mistyping someone
        // else's password must not become the "person" of the failed sign-in.
        var owner = await factory.ClientAsync(Roles.Owner);
        var account = await CreateAccountAsync(owner);

        var response = await LoginAsync(owner, account.Username, "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var entry = Assert.Single(await SignInEntriesAsync(account.Username));
        Assert.Equal("auth.login_failed", entry.Action);
        Assert.Null(entry.ActorId);
        Assert.Null(entry.ActorName);
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account_and_each_later_attempt_records_a_lockout()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var account = await CreateAccountAsync(owner);
        var client = factory.CreateClient();

        for (var i = 0; i < 3; i++) await LoginAsync(client, account.Username, "wrong-password");
        var afterLock = await LoginAsync(client, account.Username, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.Forbidden, afterLock.StatusCode);
        var entries = await SignInEntriesAsync(account.Username);
        Assert.Equal(["auth.login_failed", "auth.login_failed", "auth.locked_out", "auth.locked_out"], entries.Select(e => e.Action));
        foreach (var entry in entries.Where(e => e.Action == "auth.locked_out"))
        {
            Assert.Equal($"Account locked after failed sign-ins: \"{account.Username}\"", entry.Summary);
            Assert.Null(entry.ActorId);
            Assert.Null(entry.ActorName);
        }
    }

    [Fact]
    public async Task A_failed_sign_in_keeps_only_the_first_hundred_characters_of_the_username()
    {
        var typed = Guid.NewGuid().ToString("N") + new string('z', 150);
        var client = factory.CreateClient();

        var response = await LoginAsync(client, $"  {typed}  ", "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var expected = typed[..100];
        var entry = Assert.Single(await SignInEntriesAsync(expected));
        Assert.Equal(100, entry.Username!.Length);
        Assert.Equal("auth.login_failed", entry.Action);
        Assert.Equal($"Failed sign-in for \"{expected}\"", entry.Summary);
    }

    [Fact]
    public async Task A_sign_in_that_is_missing_a_field_records_nothing()
    {
        var before = await CountAsync(AuditAreas.SignIn);

        var response = await LoginAsync(factory.CreateClient(), " ", "x");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.SignIn));
    }

    // ---- secrets ----

    [Fact]
    public async Task No_entry_contains_a_password_that_was_used()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var secret = "Sup3r-Secret-" + Guid.NewGuid().ToString("N")[..8] + "!";
        var wrongSecret = "Wr0ng-Secret-" + Guid.NewGuid().ToString("N")[..8] + "!";
        var username = NewUsername();

        var created = await owner.PostJsonAsync(UsersUrl, new CreateUserRequest(username, "Secret Keeper", secret, Roles.Staff));
        var id = (await created.ReadAsAsync<UserDto>()).Id;
        await ResetAsync(owner, id, NewPassword + secret);
        await LoginAsync(factory.CreateClient(), username, wrongSecret);
        await LoginAsync(factory.CreateClient(), username, NewPassword + secret);

        var all = JsonSerializer.Serialize(await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().ToListAsync()));
        Assert.Contains(username, all); // the entries exist, so the check below means something
        foreach (var password in new[] { secret, wrongSecret, NewPassword, ApiFactory.Password })
            Assert.DoesNotContain(password, all);
    }
}
