using System.Net;
using MedicalDepot.Application.Auth;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Infrastructure.Caching;
using MedicalDepot.Infrastructure.Identity;
using MedicalDepot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// Which endpoint family each role reaches with the default grants. Read-only: it never changes a grant, so it always sees the defaults.
/// </summary>
public class RbacMatrixTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // One representative read route per module. Stock movements answer 404 for an unknown product, which still proves the caller got past authorization.
    private static readonly (string Permission, string Url, HttpStatusCode Allowed)[] Families =
    [
        (Permissions.Dashboard, "/api/admin/dashboard/summary", HttpStatusCode.OK),
        (Permissions.Products, "/api/admin/products", HttpStatusCode.OK),
        (Permissions.Products, "/api/admin/categories", HttpStatusCode.OK),
        (Permissions.Products, "/api/admin/products/00000000-0000-0000-0000-000000000001/stock-movements", HttpStatusCode.NotFound),
        (Permissions.Purchasing, "/api/admin/suppliers", HttpStatusCode.OK),
        (Permissions.Purchasing, "/api/admin/purchase-orders", HttpStatusCode.OK),
        (Permissions.Inquiries, "/api/admin/inquiries", HttpStatusCode.OK),
        (Permissions.RecordSales, "/api/admin/sales", HttpStatusCode.OK),
        (Permissions.RecordSales, "/api/admin/sales/product-options", HttpStatusCode.OK),
        (Permissions.RecordSales, "/api/admin/sales/00000000-0000-0000-0000-000000000001", HttpStatusCode.NotFound),
        (Permissions.Sales, "/api/admin/sales/summary", HttpStatusCode.OK),
        (Permissions.Users, "/api/admin/users", HttpStatusCode.OK),
        (Permissions.SystemConfig, "/api/admin/settings", HttpStatusCode.OK),
        (Permissions.Roles, "/api/admin/roles", HttpStatusCode.OK),
        (Permissions.Reports, "/api/admin/reports/options", HttpStatusCode.OK),
        (Permissions.Audit, "/api/admin/audit", HttpStatusCode.OK),
        (Permissions.Audit, "/api/admin/audit/filters", HttpStatusCode.OK),
    ];

    [Fact]
    public async Task Anonymous_callers_get_401_everywhere()
    {
        var client = factory.CreateClient();

        foreach (var (_, url, _) in Families)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData(Roles.SuperAdmin, new[] { "dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "reports", "users", "system_config", "roles", "audit" })]
    [InlineData(Roles.Owner, new[] { "dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "reports", "users", "audit" })]
    [InlineData(Roles.Staff, new[] { "products", "purchasing", "inquiries", "record_sales" })]
    [InlineData(Roles.Investor, new[] { "dashboard", "reports" })]
    public async Task Each_role_reaches_exactly_its_default_modules(string role, string[] granted)
    {
        var client = await factory.ClientAsync(role);

        foreach (var (permission, url, allowed) in Families)
        {
            var expected = granted.Contains(permission) ? allowed : HttpStatusCode.Forbidden;
            Assert.True(expected == (await client.GetAsync(url)).StatusCode, $"{role} {url} should be {expected}");
        }
    }

    [Fact]
    public async Task The_owner_is_forbidden_from_system_settings_and_roles_for_every_method()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/admin/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostJsonAsync("/api/admin/settings", new { name = "x", value = "1" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutJsonAsync("/api/admin/settings", new { items = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/admin/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutJsonAsync("/api/admin/roles", new { roles = Array.Empty<object>() })).StatusCode);
    }

    [Fact]
    public async Task Public_endpoints_stay_open_to_everyone()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/catalog/products")).StatusCode);
    }

    // ---- /api/auth/me and login ----

    [Theory]
    [InlineData(Roles.SuperAdmin, new[] { "dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "reports", "users", "system_config", "roles", "audit" })]
    [InlineData(Roles.Owner, new[] { "dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "reports", "users", "audit" })]
    [InlineData(Roles.Staff, new[] { "products", "purchasing", "inquiries", "record_sales" })]
    [InlineData(Roles.Investor, new[] { "dashboard", "reports" })]
    public async Task Me_returns_the_callers_permissions_in_registry_order(string role, string[] granted)
    {
        var client = await factory.ClientAsync(role);

        var me = await (await client.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>();

        Assert.Equal(granted, me.Permissions);
        Assert.Equal([role], me.Roles);
    }

    [Fact]
    public async Task Login_returns_the_same_permissions_as_me()
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new { username = ApiFactory.OwnerUsername, password = ApiFactory.Password });

        var login = await response.ReadAsAsync<LoginResponse>();

        Assert.Equal(["dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "reports", "users", "audit"], login.Permissions);
    }

    [Fact]
    public async Task A_user_with_several_roles_holds_the_union_of_their_permissions()
    {
        var username = await factory.CreateUserAsync(Roles.Staff);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            await users.AddToRoleAsync((await users.FindByNameAsync(username))!, Roles.Investor);
        }
        var client = factory.CreateClient();
        var login = await (await client.PostJsonAsync("/api/auth/login", new { username, password = ApiFactory.Password })).ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", login.AccessToken);

        var me = await (await client.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>();

        Assert.Equal(["dashboard", "products", "purchasing", "inquiries", "record_sales", "reports"], me.Permissions);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/dashboard/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
    }

    // Every /api/admin endpoint and the permission it requires ("a&b": it takes both). Adding an admin route without a row here, removing a row's
    // route, or changing (or dropping) a route's permission makes the test below fail.
    private static readonly string[] ExpectedAdminRoutes =
    [
        "GET /api/admin/dashboard/summary => dashboard",
        "GET /api/admin/reports/options => reports",
        "GET /api/admin/reports/top-inquired => reports",
        "GET /api/admin/reports/demand-vs-stock => reports",
        "GET /api/admin/reports/inquiry-volume => reports",
        "GET /api/admin/reports/open-inquiries => reports",
        "GET /api/admin/reports/sales => reports&sales",
        "GET /api/admin/reports/sales/{day} => reports&sales",
        "GET /api/admin/categories => products",
        "POST /api/admin/categories => products",
        "GET /api/admin/products => products",
        "GET /api/admin/products/{id:guid} => products",
        "POST /api/admin/products => products",
        "PUT /api/admin/products/{id:guid} => products",
        "PUT /api/admin/products/{id:guid}/photo => products",
        "DELETE /api/admin/products/{id:guid}/photo => products",
        "GET /api/admin/products/{productId:guid}/stock-movements => products",
        "POST /api/admin/products/{productId:guid}/stock-movements => products",
        "GET /api/admin/products/{productId:guid}/batches => products",
        "PUT /api/admin/products/{productId:guid}/batches/{batchId:guid} => products",
        "GET /api/admin/suppliers => purchasing",
        "POST /api/admin/suppliers => purchasing",
        "PUT /api/admin/suppliers/{id:guid} => purchasing",
        "GET /api/admin/purchase-orders => purchasing",
        "GET /api/admin/purchase-orders/product-options => purchasing",
        "GET /api/admin/purchase-orders/{id:guid} => purchasing",
        "POST /api/admin/purchase-orders => purchasing",
        "PUT /api/admin/purchase-orders/{id:guid} => purchasing",
        "POST /api/admin/purchase-orders/{id:guid}/order => purchasing",
        "POST /api/admin/purchase-orders/{id:guid}/cancel => purchasing",
        "POST /api/admin/purchase-orders/{id:guid}/close => purchasing",
        "POST /api/admin/purchase-orders/{id:guid}/receipts => purchasing",
        "GET /api/admin/inquiries => inquiries",
        "GET /api/admin/inquiries/customers => inquiries",
        "GET /api/admin/inquiries/follow-up-count => inquiries",
        "PUT /api/admin/inquiries/status => inquiries",
        "PUT /api/admin/inquiries/{id:guid}/status => inquiries",
        "POST /api/admin/inquiries/{id:guid}/notes => inquiries",
        "PUT /api/admin/inquiries/{id:guid}/follow-up => inquiries",
        "GET /api/admin/inquiries/{id:guid}/sale-draft => inquiries",
        "POST /api/admin/inquiries/{id:guid}/sale => inquiries",
        "GET /api/admin/sales => record_sales",
        "POST /api/admin/sales => record_sales",
        "GET /api/admin/sales/product-options => record_sales",
        "GET /api/admin/sales/store-info => record_sales|inquiries|sales",
        "GET /api/admin/sales/{id:guid} => record_sales",
        "GET /api/admin/sales/summary => sales",
        "POST /api/admin/sales/{id:guid}/void => sales",
        "PUT /api/admin/sales/{id:guid}/payment => sales",
        "GET /api/admin/cash-counts/today => record_sales",
        "PUT /api/admin/cash-counts/today => record_sales",
        "GET /api/admin/cash-counts => record_sales&sales",
        "GET /api/admin/users => users",
        "GET /api/admin/users/roles => users",
        "POST /api/admin/users => users",
        "PUT /api/admin/users/{id} => users",
        "POST /api/admin/users/{id}/password => users",
        "POST /api/admin/users/{id}/unlock => users",
        "GET /api/admin/settings => system_config",
        "POST /api/admin/settings => system_config",
        "PUT /api/admin/settings => system_config",
        "GET /api/admin/roles => roles",
        "PUT /api/admin/roles => roles",
        "POST /api/admin/roles => roles",
        "DELETE /api/admin/roles/{name} => roles",
        "GET /api/admin/audit => audit",
        "GET /api/admin/audit/filters => audit",
    ];

    [Fact]
    public async Task Every_admin_route_requires_exactly_the_permission_in_the_table()
    {
        _ = factory.Server;
        var endpoints = factory.Services.GetServices<Microsoft.AspNetCore.Routing.EndpointDataSource>()
            .SelectMany(s => s.Endpoints)
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/admin", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var actual = new List<string>();
        foreach (var endpoint in endpoints)
        {
            var pattern = endpoint.RoutePattern.RawText!.TrimEnd('/');
            var methods = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? [];
            var policies = endpoint.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>()
                .Select(a => a.Policy).Where(p => p is not null).ToList();
            Assert.Empty(endpoint.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>());
            Assert.NotEmpty(policies);
            Assert.All(policies, p => Assert.StartsWith("permission:", p)); // no old role policy stacked on top
            var permission = string.Join("&", policies.Select(p => p!["permission:".Length..]));
            foreach (var method in methods) actual.Add($"{method} {pattern} => {permission}");
        }

        Assert.Equal(ExpectedAdminRoutes.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }
}

/// <summary>The SuperAdmin account seed.</summary>
public class SuperAdminSeedTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("superadmin")]
    [InlineData("SUPERADMIN")]
    [InlineData("  SuperAdmin ")]
    public async Task The_seeded_superadmin_logs_in_whatever_the_username_case(string username)
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new { username, password = ApiFactory.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.ReadAsAsync<LoginResponse>();
        Assert.Equal("superadmin", login.Username);
        Assert.Equal("Super Admin", login.FullName);
        Assert.Equal([Roles.SuperAdmin], login.Roles);
        Assert.Equal(["dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "reports", "users", "system_config", "roles", "audit"], login.Permissions);
    }

    [Fact]
    public async Task Seeding_again_creates_no_second_account_and_keeps_the_existing_password()
    {
        _ = factory.Server;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Seed:OwnerUsername"] = ApiFactory.OwnerUsername,
            ["Seed:OwnerPassword"] = "Changed#Owner1",
            ["Seed:SuperAdminUsername"] = "SuperAdmin", // another casing of the existing name
            ["Seed:SuperAdminPassword"] = "Changed#Admin1",
        }).Build();

        using (var scope = factory.Services.CreateScope())
        {
            await IdentitySeeder.SeedAsync(scope.ServiceProvider, config);
            await IdentitySeeder.SeedAsync(scope.ServiceProvider, config);
        }

        var superAdmins = await factory.WithDbAsync(db => db.Users.CountAsync(u => u.NormalizedUserName == "SUPERADMIN"));
        Assert.Equal(1, superAdmins);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new { username = "superadmin", password = ApiFactory.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new { username = "superadmin", password = "Changed#Admin1" })).StatusCode);
    }

    [Fact]
    public async Task Nothing_is_created_when_the_seed_is_not_configured()
    {
        _ = factory.Server;
        var before = await factory.WithDbAsync(db => db.Users.CountAsync());
        var blank = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Seed:SuperAdminUsername"] = "",
            ["Seed:SuperAdminPassword"] = "",
        }).Build();

        using (var scope = factory.Services.CreateScope())
            await IdentitySeeder.SeedAsync(scope.ServiceProvider, blank);

        Assert.Equal(before, await factory.WithDbAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task The_users_api_never_creates_owner_or_superadmin_accounts()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        foreach (var role in new[] { Roles.Owner, Roles.SuperAdmin })
        {
            var response = await owner.PostJsonAsync("/api/admin/users",
                new { username = $"x-{Guid.NewGuid():N}", fullName = "X", password = "Str0ng!pass", role });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }
}

/// <summary>The default grants written by the AddRolePermissions migration, and the seeder leaving them alone.</summary>
public class RbacSeedingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly (string Role, string Permission)[] Defaults =
    [
        ("Owner", "dashboard"), ("Owner", "products"), ("Owner", "inquiries"), ("Owner", "record_sales"), ("Owner", "sales"), ("Owner", "reports"), ("Owner", "users"), ("Owner", "audit"), ("Owner", "purchasing"),
        ("Staff", "products"), ("Staff", "purchasing"), ("Staff", "inquiries"), ("Staff", "record_sales"),
        ("Investor", "dashboard"), ("Investor", "reports"),
    ];

    private static async Task<List<(string Role, string Permission)>> GrantsAsync(AppDbContext db) =>
        (await db.RolePermissions.AsNoTracking().OrderBy(r => r.RoleName).ThenBy(r => r.Permission).ToListAsync())
            .Select(r => (r.RoleName, r.Permission)).ToList();

    [Fact]
    public async Task A_fresh_database_has_the_default_grants_and_the_owner_has_no_system_config()
    {
        var grants = await factory.WithDbAsync(GrantsAsync);

        Assert.Equal(Defaults.OrderBy(d => d.Role).ThenBy(d => d.Permission), grants);
        Assert.DoesNotContain(grants, g => g.Role == "Owner" && g.Permission == "system_config");
        Assert.DoesNotContain(grants, g => g.Role == "SuperAdmin"); // computed in code, never stored
    }

    [Fact]
    public async Task The_seeder_does_not_re_add_a_grant_that_was_removed()
    {
        await factory.WithDbAsync(db => db.RolePermissions.Where(r => r.RoleName == "Staff" && r.Permission == "inquiries").ExecuteDeleteAsync());
        try
        {
            using (var scope = factory.Services.CreateScope())
            {
                await IdentitySeeder.SeedAsync(scope.ServiceProvider, factory.Services.GetRequiredService<IConfiguration>());
                await IdentitySeeder.SeedAsync(scope.ServiceProvider, factory.Services.GetRequiredService<IConfiguration>());
            }

            var grants = await factory.WithDbAsync(GrantsAsync);
            Assert.DoesNotContain(("Staff", "inquiries"), grants);
            Assert.Contains(("Staff", "products"), grants);
            // The reloaded cache agrees with the database.
            var staff = await factory.ClientAsync(Roles.Staff);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/admin/inquiries")).StatusCode);
        }
        finally
        {
            await factory.WithDbAsync(async db =>
            {
                db.RolePermissions.Add(new RolePermission { RoleName = "Staff", Permission = "inquiries" });
                await db.SaveChangesAsync();
                await factory.Services.GetRequiredService<PermissionCache>().RefreshAsync(db);
            });
        }
    }

    [Fact]
    public async Task Upgrading_an_existing_database_inserts_the_defaults_once()
    {
        await using var scratch = await SettingsRenameMigrationTests.ScratchDatabase.CreateAsync();
        var db = scratch.Db;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261207034056_RenameSettingsToSnakeCase"); // the schema before RBAC

        await migrator.MigrateAsync();

        Assert.Equal(Defaults.OrderBy(d => d.Role).ThenBy(d => d.Permission), await GrantsAsync(db));
    }

    [Fact]
    public void The_stored_defaults_only_use_registered_permissions()
    {
        Assert.All(Defaults, d => Assert.True(Permissions.IsKnown(d.Permission)));
        Assert.All(Defaults, d => Assert.Contains(d.Role, Roles.BuiltIn));
    }
}

/// <summary>Collects log messages so a test can assert that a problem was reported at ERROR level.</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly List<(LogLevel Level, string Message)> _entries = [];

    public IReadOnlyList<(LogLevel Level, string Message)> Errors
    {
        get
        {
            lock (_entries) return _entries.Where(e => e.Level >= LogLevel.Error).ToList();
        }
    }

    public void Clear()
    {
        lock (_entries) _entries.Clear();
    }

    public ILogger CreateLogger(string categoryName) => new Capture(this);

    public void Dispose()
    {
    }

    private sealed class Capture(CapturingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (owner._entries) owner._entries.Add((logLevel, formatter(state, exception)));
        }
    }
}

/// <summary>A SuperAdmin seed that cannot do its job is reported loudly, never crashes startup and never promotes an existing account.</summary>
public class SuperAdminSeedSafetyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static IConfiguration Config(string? ownerUsername, string? superAdminUsername) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Seed:OwnerUsername"] = ownerUsername,
            ["Seed:OwnerPassword"] = ApiFactory.Password,
            ["Seed:SuperAdminUsername"] = superAdminUsername,
            ["Seed:SuperAdminPassword"] = ApiFactory.Password,
        }).Build();

    private (WebApplicationFactory<Program> Host, CapturingLoggerProvider Logs) NewHost()
    {
        var logs = new CapturingLoggerProvider();
        var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddLogging(l => l.AddProvider(logs))));
        _ = host.Server;
        logs.Clear(); // what the host logged while starting is not under test
        return (host, logs);
    }

    private static async Task<bool> IsSuperAdminAsync(IServiceProvider services, string username)
    {
        var users = services.GetRequiredService<UserManager<AppUser>>();
        return await users.FindByNameAsync(username) is { } user && await users.IsInRoleAsync(user, Roles.SuperAdmin);
    }

    [Fact]
    public async Task A_superadmin_username_taken_by_a_non_superadmin_is_an_error_and_the_account_is_not_promoted()
    {
        var (host, logs) = NewHost();
        using var _ = host;
        var taken = await factory.CreateUserAsync(Roles.Staff);
        using var scope = host.Services.CreateScope();

        await IdentitySeeder.SeedAsync(scope.ServiceProvider, Config(ApiFactory.OwnerUsername, taken)); // must not throw

        var error = Assert.Single(logs.Errors);
        Assert.Contains(taken, error.Message);
        Assert.Contains("not a SuperAdmin", error.Message);
        Assert.Contains("not promoted", error.Message);
        Assert.False(await IsSuperAdminAsync(scope.ServiceProvider, taken));
    }

    [Fact]
    public async Task A_superadmin_username_equal_to_the_owner_username_is_an_error_and_the_owner_is_not_promoted()
    {
        var (host, logs) = NewHost();
        using var _ = host;
        using var scope = host.Services.CreateScope();

        await IdentitySeeder.SeedAsync(scope.ServiceProvider, Config(ApiFactory.OwnerUsername, "  OWNER "));

        var error = Assert.Single(logs.Errors);
        Assert.Contains("Seed:OwnerUsername", error.Message);
        Assert.Contains("not promoted", error.Message);
        Assert.False(await IsSuperAdminAsync(scope.ServiceProvider, ApiFactory.OwnerUsername));
        Assert.True(await IsSuperAdminAsync(scope.ServiceProvider, ApiFactory.SuperAdminUsername)); // the real one is untouched
    }

    [Fact]
    public async Task A_healthy_seed_logs_no_error()
    {
        var (host, logs) = NewHost();
        using var _ = host;
        using var scope = host.Services.CreateScope();

        await IdentitySeeder.SeedAsync(scope.ServiceProvider, Config(ApiFactory.OwnerUsername, ApiFactory.SuperAdminUsername));

        Assert.Empty(logs.Errors);
    }
}

/// <summary>Own database, because the test removes the only SuperAdmin from its role for a moment.</summary>
public class NoSuperAdminSeedTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Startup_logs_an_error_when_nobody_holds_the_superadmin_role_and_does_not_crash()
    {
        var logs = new CapturingLoggerProvider();
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddLogging(l => l.AddProvider(logs))));
        _ = host.Server;
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var superAdmin = (await users.FindByNameAsync(ApiFactory.SuperAdminUsername))!;
        await users.RemoveFromRoleAsync(superAdmin, Roles.SuperAdmin);
        logs.Clear();
        try
        {
            var blank = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

            await IdentitySeeder.SeedAsync(scope.ServiceProvider, blank); // must not throw

            var error = Assert.Single(logs.Errors);
            Assert.Contains("SuperAdmin", error.Message);
            Assert.Contains("System Config and Roles cannot be opened", error.Message);
        }
        finally
        {
            await users.AddToRoleAsync(superAdmin, Roles.SuperAdmin);
        }
    }
}
