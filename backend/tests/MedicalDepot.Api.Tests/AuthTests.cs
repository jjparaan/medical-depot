using System.Net;
using MedicalDepot.Api.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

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

    // ---- throttling ----

    private static HttpClient ClientFrom(WebApplicationFactory<Program> host, string ip)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(TestClientIpStartupFilter.Header, ip);
        return client;
    }

    [Fact]
    public async Task Login_is_rate_limited_per_client_ip()
    {
        using var limited = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:LoginPerMinute"] = "3" })));
        var attacker = ClientFrom(limited, "10.2.0.1");
        var bystander = ClientFrom(limited, "10.2.0.2");
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
            statuses.Add((await attacker.PostJsonAsync("/api/auth/login", new { email = "nobody@test.local", password = "wrong" })).StatusCode);

        // Even the right password is refused while the window is exhausted...
        var correct = await attacker.PostJsonAsync("/api/auth/login", new { email = ApiFactory.OwnerEmail, password = ApiFactory.Password });
        // ...but another client is unaffected.
        var other = await bystander.PostJsonAsync("/api/auth/login", new { email = ApiFactory.OwnerEmail, password = ApiFactory.Password });

        Assert.Equal(
            new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests },
            statuses);
        Assert.Equal(HttpStatusCode.TooManyRequests, correct.StatusCode);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task Unknown_and_known_emails_get_identical_failure_responses()
    {
        var client = factory.CreateClient();

        var unknown = await client.PostJsonAsync("/api/auth/login", new { email = "nobody@test.local", password = "wrong-password" });
        var known = await client.PostJsonAsync("/api/auth/login", new { email = await factory.CreateUserAsync(Roles.Staff), password = "wrong-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(WithoutTraceId(await known.Content.ReadAsStringAsync()), WithoutTraceId(await unknown.Content.ReadAsStringAsync()));
    }

    private static string WithoutTraceId(string json) => System.Text.RegularExpressions.Regex.Replace(json, "\"traceId\":\"[^\"]*\"", "");
}
