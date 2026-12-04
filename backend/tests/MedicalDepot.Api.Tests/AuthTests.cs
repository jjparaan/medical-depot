using System.Net;
using MedicalDepot.Api.Auth;

namespace MedicalDepot.Api.Tests;

public class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Login_with_valid_credentials_returns_token_and_roles()
    {
        var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/auth/login",
            new { email = ApiFactory.OwnerEmail, password = ApiFactory.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.ReadAsAsync<LoginResponse>();
        Assert.False(string.IsNullOrWhiteSpace(body.AccessToken));
        Assert.Contains(Roles.Owner, body.Roles);
        Assert.True(body.ExpiresAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/auth/login",
            new { email = ApiFactory.OwnerEmail, password = "definitely-wrong" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_unknown_email_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/auth/login",
            new { email = "nobody@test.local", password = ApiFactory.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_missing_fields_returns_400_validation_problem()
    {
        var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/auth/login", new { email = "", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Account_is_locked_after_five_failed_attempts()
    {
        var email = await factory.CreateUserAsync(Roles.Staff);
        var client = factory.CreateClient();

        for (var i = 0; i < 5; i++)
            await client.PostJsonAsync("/api/auth/login", new { email, password = "wrong-password" });

        var response = await client.PostJsonAsync("/api/auth/login", new { email, password = ApiFactory.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_without_token_returns_401()
    {
        var response = await factory.CreateClient().GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_with_token_returns_profile_and_roles()
    {
        var client = await factory.ClientAsync(Roles.Staff);

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.ReadAsAsync<MeResponse>();
        Assert.StartsWith("staff-", me.Email);
        Assert.Equal(new[] { Roles.Staff }, me.Roles);
    }
}
