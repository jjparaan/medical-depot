using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Users;

namespace MedicalDepot.Api.Tests;

public class UserTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CreateUserRequest NewUser(string role = Roles.Staff) =>
        new($"new-{Guid.NewGuid():N}@test.local", "New Person", "Str0ng!pass", role);

    [Fact]
    public async Task Owner_can_create_a_staff_user_who_can_then_log_in()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser(Roles.Staff);

        var response = await owner.PostJsonAsync("/api/admin/users", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.ReadAsAsync<UserDto>();
        Assert.Equal(request.Email, created.Email);
        Assert.Equal(new[] { Roles.Staff }, created.Roles);

        var login = await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new { email = request.Email, password = request.Password });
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
    public async Task Duplicate_email_is_rejected()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser();
        await owner.PostJsonAsync("/api/admin/users", request);

        var response = await owner.PostJsonAsync("/api/admin/users", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("email", await response.Content.ReadAsStringAsync());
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
        Assert.Contains(users, u => u.Email == request.Email && u.Roles.Contains(Roles.Investor));
        Assert.Contains(users, u => u.Email == ApiFactory.OwnerEmail);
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
