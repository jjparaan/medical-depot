using System.Net.Http.Headers;
using MedicalDepot.Application.Auth;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Infrastructure.Caching;
using MedicalDepot.Infrastructure.Identity;
using MedicalDepot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// TestServer leaves <c>RemoteIpAddress</c> null, so every request would share one rate-limit partition.
/// A request carrying <see cref="Header"/> gets that value as its client IP, letting tests exercise per-IP behaviour.
/// </summary>
public sealed class TestClientIpStartupFilter : IStartupFilter
{
    public const string Header = "X-Test-Client-Ip";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextMiddleware) =>
        {
            if (context.Request.Headers.TryGetValue(Header, out var ip) && System.Net.IPAddress.TryParse(ip, out var address))
                context.Connection.RemoteIpAddress = address;
            return nextMiddleware();
        });
        next(app);
    };
}

/// <summary>
/// Boots the API against a brand-new PostgreSQL database that is dropped when the fixture is disposed.
/// One instance per test class (use <c>IClassFixture&lt;ApiFactory&gt;</c>).
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string OwnerUsername = "owner";
    public const string SuperAdminUsername = "superadmin";
    public const string Password = "Passw0rd!test";

    private readonly string _adminConnectionString =
        Environment.GetEnvironmentVariable("MD_TEST_PG")
        ?? "Host=localhost;Port=5432;Username=postgres;Password=postgres";

    private readonly string _databaseName = $"md_test_{Guid.NewGuid():N}";

    private string TestConnectionString =>
        new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = _databaseName }.ToString();

    public async Task InitializeAsync()
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", connection);
        await command.ExecuteNonQueryAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = TestConnectionString,
                ["Database:MigrateOnStartup"] = "true",
                ["Jwt:Key"] = "test-only-signing-key-0123456789-abcdefghij",
                ["Jwt:Issuer"] = "medical-depot-tests",
                ["Jwt:Audience"] = "medical-depot-tests",
                ["Seed:OwnerUsername"] = OwnerUsername,
                ["Seed:OwnerPassword"] = Password,
                ["Seed:SuperAdminUsername"] = SuperAdminUsername,
                ["Seed:SuperAdminPassword"] = Password,
                // The test host runs as Development, whose settings enable demo data; tests arrange their own data.
                ["Seed:DemoData"] = "false",
                ["RateLimiting:InquiriesPerMinute"] = "1000",
                ["RateLimiting:LoginPerMinute"] = "1000",
            });
        });
        builder.ConfigureServices(services => services.AddTransient<IStartupFilter, TestClientIpStartupFilter>());
    }

    /// <summary>Runs <paramref name="action"/> with a scoped <see cref="AppDbContext"/> (for arranging test data).</summary>
    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        _ = Server; // ensure the host has started
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public Task WithDbAsync(Func<AppDbContext, Task> action) =>
        WithDbAsync<int>(async db =>
        {
            await action(db);
            return 0;
        });

    /// <summary>Creates a user with the given role directly in the database and returns its username.</summary>
    public async Task<string> CreateUserAsync(string role)
    {
        _ = Server;
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var username = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}";
        var user = new AppUser { UserName = username, FullName = $"Test {role}" };
        var created = await users.CreateAsync(user, Password);
        if (!created.Succeeded)
            throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, role);
        return username;
    }

    /// <summary>
    /// Arranges a custom role directly in the database, with the given grants, and refreshes the permission cache.
    /// Returns its name (a unique one unless <paramref name="name"/> is given).
    /// </summary>
    public async Task<string> CreateCustomRoleAsync(string? name = null, params string[] permissions)
    {
        _ = Server;
        name ??= "Role" + Guid.NewGuid().ToString("N")[..8];
        using var scope = Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var created = await roles.CreateAsync(new IdentityRole(name));
        if (!created.Succeeded)
            throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var permission in permissions)
            db.RolePermissions.Add(new RolePermission { RoleName = name, Permission = permission });
        await db.SaveChangesAsync();
        await Services.GetRequiredService<PermissionCache>().RefreshAsync(db);
        return name;
    }

    /// <summary>
    /// Returns a client. With no role it is anonymous; otherwise it is logged in (via the real login endpoint)
    /// as the seeded owner or superadmin, or as a freshly created Staff/Investor user.
    /// </summary>
    public async Task<HttpClient> ClientAsync(string? role = null)
    {
        var client = CreateClient();
        if (role is null) return client;

        var username = role switch
        {
            Roles.Owner => OwnerUsername,
            Roles.SuperAdmin => SuperAdminUsername,
            _ => await CreateUserAsync(role),
        };
        var response = await client.PostJsonAsync("/api/auth/login", new { username, password = Password });
        response.EnsureSuccessStatusCode();
        var login = await response.ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }
}
