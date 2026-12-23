using System.Net;
using System.Net.Http.Headers;
using MedicalDepot.Application.Auth;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Infrastructure.Caching;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// A committed revocation must never stay ineffective: the post-write refresh retries, and a background refresher
/// reloads the snapshot on a timer (here every second) and survives failures.
/// </summary>
public class PermissionCacheRecoveryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private (WebApplicationFactory<Program> Host, FlakyPermissionCache Cache) NewHost()
    {
        var cache = new FlakyPermissionCache();
        var host = factory.WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["Rbac:RefreshSeconds"] = "1" }));
            b.ConfigureServices(s => s.AddSingleton<PermissionCache>(cache));
        });
        return (host, cache);
    }

    private async Task<HttpClient> StaffOnAsync(WebApplicationFactory<Program> host)
    {
        var username = await factory.CreateUserAsync(Roles.Staff);
        var client = host.CreateClient();
        var login = await (await client.PostJsonAsync("/api/auth/login", new { username, password = ApiFactory.Password })).ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    [Fact]
    public async Task The_refresh_after_a_write_is_retried_so_a_brief_failure_does_not_leave_the_revocation_ineffective()
    {
        var (host, cache) = NewHost();
        using var _ = host;
        var superAdmin = await SystemSettingsTests.SuperAdminOnAsync(host);
        var staff = await StaffOnAsync(host);
        try
        {
            cache.FailNext(2); // the first two attempts fail, the third succeeds

            var response = await RolesApi.PutAsync(superAdmin, RolesApi.Item("Staff", "inquiries"));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/admin/products")).StatusCode); // already in force
        }
        finally
        {
            cache.FailNext(0);
            await RolesApi.SetAsync(superAdmin, Roles.Staff, "products", "purchasing", "inquiries", "record_sales");
        }
    }

    [Fact]
    public async Task A_revocation_whose_refresh_keeps_failing_takes_effect_through_the_background_refresher()
    {
        var (host, cache) = NewHost();
        using var _ = host;
        var superAdmin = await SystemSettingsTests.SuperAdminOnAsync(host);
        var staff = await StaffOnAsync(host);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/admin/products")).StatusCode);
        try
        {
            cache.FailRefresh = true; // the write commits, every post-write attempt fails
            // A background tick that started before this point could still publish after the write; let it finish first.
            await Task.Delay(TimeSpan.FromMilliseconds(1500));

            var response = await RolesApi.PutAsync(superAdmin, RolesApi.Item("Staff", "inquiries"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            // The old snapshot stays in force while refreshes fail, across several background ticks (which must not crash the loop)...
            await Task.Delay(TimeSpan.FromMilliseconds(2500));
            Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/admin/products")).StatusCode);

            // ...and the first tick after the database becomes reachable again applies the revocation.
            cache.FailRefresh = false;
            Assert.Equal(HttpStatusCode.Forbidden, await WaitForStatusAsync(staff, "/api/admin/products", HttpStatusCode.Forbidden, TimeSpan.FromSeconds(8)));
        }
        finally
        {
            cache.FailRefresh = false;
            await RolesApi.SetAsync(superAdmin, Roles.Staff, "products", "purchasing", "inquiries", "record_sales");
        }
    }

    [Fact]
    public async Task A_change_written_behind_the_apis_back_is_picked_up_within_the_interval()
    {
        // Models another API instance (or a manual fix) changing a grant: this process's cache never saw the write.
        var (host, _) = NewHost();
        using var _ = host;
        var staff = await StaffOnAsync(host);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/admin/products")).StatusCode);
        await factory.WithDbAsync(db =>
            db.RolePermissions.Where(r => r.RoleName == Roles.Staff && r.Permission == Permissions.Products).ExecuteDeleteAsync());
        try
        {
            Assert.Equal(HttpStatusCode.Forbidden, await WaitForStatusAsync(staff, "/api/admin/products", HttpStatusCode.Forbidden, TimeSpan.FromSeconds(8)));
        }
        finally
        {
            await factory.WithDbAsync(async db =>
            {
                db.RolePermissions.Add(new RolePermission { RoleName = Roles.Staff, Permission = Permissions.Products });
                await db.SaveChangesAsync();
                await factory.Services.GetRequiredService<PermissionCache>().RefreshAsync(db);
            });
        }
    }

    private static async Task<HttpStatusCode> WaitForStatusAsync(HttpClient client, string url, HttpStatusCode wanted, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var status = (await client.GetAsync(url)).StatusCode;
            if (status == wanted || DateTime.UtcNow > deadline) return status;
            await Task.Delay(200);
        }
    }
}
