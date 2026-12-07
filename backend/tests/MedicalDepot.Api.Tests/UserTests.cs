using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

public class UserTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CreateUserRequest NewUser(string role = Roles.Staff) =>
        new($"new-{Guid.NewGuid():N}", "New Person", "Str0ng!pass", role);

    [Fact]
    public async Task Owner_can_create_a_staff_user_who_can_then_log_in()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser(Roles.Staff);

        var response = await owner.PostJsonAsync("/api/admin/users", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.ReadAsAsync<UserDto>();
        Assert.Equal(request.Username, created.Username);
        Assert.Equal(new[] { Roles.Staff }, created.Roles);

        var login = await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new { username = request.Username, password = request.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Creating_a_user_with_the_owner_role_is_rejected()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var response = await owner.PostJsonAsync("/api/admin/users", NewUser(Roles.Owner));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("role", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Duplicate_username_is_rejected()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser();
        await owner.PostJsonAsync("/api/admin/users", request);

        var response = await owner.PostJsonAsync("/api/admin/users", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("username", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Username_differing_only_by_case_is_a_duplicate()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser() with { Username = $"Casey-{Guid.NewGuid():N}" };
        Assert.Equal(HttpStatusCode.Created, (await owner.PostJsonAsync("/api/admin/users", request)).StatusCode);

        var other = request with { Username = request.Username.ToLowerInvariant() };
        var response = await owner.PostJsonAsync("/api/admin/users", other);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("username", out _));
    }

    [Fact]
    public async Task Created_user_can_log_in_with_a_different_casing_of_the_username()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser() with { Username = $"Mixed-{Guid.NewGuid():N}" };
        await owner.PostJsonAsync("/api/admin/users", request);

        var login = await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new { username = request.Username.ToUpperInvariant(), password = request.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("slash/name")]
    [InlineData("semi;colon")]
    [InlineData("josé")]
    public async Task Invalid_username_characters_are_rejected(string username)
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var response = await owner.PostJsonAsync("/api/admin/users", NewUser() with { Username = username });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("username", out _));
    }

    [Fact]
    public async Task Missing_username_is_rejected()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var response = await owner.PostJsonAsync("/api/admin/users", NewUser() with { Username = "  " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("username", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Weak_password_is_rejected()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var response = await owner.PostJsonAsync("/api/admin/users", NewUser() with { Password = "short" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("password", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Owner_can_list_users()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser(Roles.Investor);
        await owner.PostJsonAsync("/api/admin/users", request);

        var response = await owner.GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var users = await response.ReadAsAsync<List<UserDto>>();
        Assert.Contains(users, u => u.Username == request.Username && u.Roles.Contains(Roles.Investor));
        Assert.Contains(users, u => u.Username == ApiFactory.OwnerUsername);
    }

    [Fact]
    public async Task The_owner_does_not_see_superadmin_accounts_in_the_list()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var users = await (await owner.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>();

        Assert.DoesNotContain(users, u => u.Roles.Contains(Roles.SuperAdmin));
        Assert.DoesNotContain(users, u => u.Username == ApiFactory.SuperAdminUsername);
        Assert.Contains(users, u => u.Username == ApiFactory.OwnerUsername);
    }

    [Fact]
    public async Task A_superadmin_sees_every_account_including_superadmins()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);

        var users = await (await superAdmin.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>();

        Assert.Contains(users, u => u.Username == ApiFactory.SuperAdminUsername && u.Roles.Contains(Roles.SuperAdmin));
        Assert.Contains(users, u => u.Username == ApiFactory.OwnerUsername);
    }

    [Theory]
    [InlineData(Roles.Staff)]
    [InlineData(Roles.Investor)]
    public async Task Non_owners_are_forbidden(string role)
    {
        var client = await factory.ClientAsync(role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostJsonAsync("/api/admin/users", NewUser())).StatusCode);
    }

    [Fact]
    public async Task Anonymous_requests_are_unauthorized()
    {
        var response = await factory.CreateClient().GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
