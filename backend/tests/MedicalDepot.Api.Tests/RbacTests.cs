using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Data;
using MedicalDepot.Api.Data.Migrations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
        (Permissions.Inquiries, "/api/admin/inquiries", HttpStatusCode.OK),
        (Permissions.Users, "/api/admin/users", HttpStatusCode.OK),
        (Permissions.SystemConfig, "/api/admin/settings", HttpStatusCode.OK),
        (Permissions.Roles, "/api/admin/roles", HttpStatusCode.OK),
    ];

    [Fact]
    public async Task Anonymous_callers_get_401_everywhere()
    {
        var client = factory.CreateClient();

        foreach (var (_, url, _) in Families)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData(Roles.SuperAdmin, new[] { "dashboard", "products", "inquiries", "users", "system_config", "roles" })]
    [InlineData(Roles.Owner, new[] { "dashboard", "products", "inquiries", "users" })]
    [InlineData(Roles.Staff, new[] { "products", "inquiries" })]
    [InlineData(Roles.Investor, new[] { "dashboard" })]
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
    [InlineData(Roles.SuperAdmin, new[] { "dashboard", "products", "inquiries", "users", "system_config", "roles" })]
    [InlineData(Roles.Owner, new[] { "dashboard", "products", "inquiries", "users" })]
    [InlineData(Roles.Staff, new[] { "products", "inquiries" })]
    [InlineData(Roles.Investor, new[] { "dashboard" })]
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

        Assert.Equal(["dashboard", "products", "inquiries", "users"], login.Permissions);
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

        Assert.Equal(["dashboard", "products", "inquiries"], me.Permissions);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/dashboard/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
    }

    [Fact]
    public async Task Every_admin_route_requires_a_permission()
    {
        _ = factory.Server;
        var sources = factory.Services.GetServices<Microsoft.AspNetCore.Routing.EndpointDataSource>();

        var admin = sources.SelectMany(s => s.Endpoints)
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/admin", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(admin);
        foreach (var endpoint in admin)
        {
            var policies = endpoint.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>()
                .Select(a => a.Policy).ToList();
            Assert.True(
                policies.Any(p => p is not null && p.StartsWith("permission:", StringComparison.Ordinal)),
                $"{endpoint.RoutePattern.RawText} has no permission requirement");
            Assert.Empty(endpoint.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>());
        }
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
        Assert.Equal(["dashboard", "products", "inquiries", "users", "system_config", "roles"], login.Permissions);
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
        ("Owner", "dashboard"), ("Owner", "products"), ("Owner", "inquiries"), ("Owner", "users"),
        ("Staff", "products"), ("Staff", "inquiries"),
        ("Investor", "dashboard"),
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
        Assert.All(Defaults, d => Assert.Contains(d.Role, Roles.All));
    }
}
