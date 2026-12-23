using System.Net;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

public class UserRolesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/users/roles";

    private static async Task<string[]> NamesAsync(HttpClient client) => await (await client.GetAsync(Url)).ReadAsAsync<string[]>();

    [Fact]
    public async Task The_list_needs_the_users_module()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Staff)).GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Investor)).GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task The_owner_is_offered_staff_investor_and_every_custom_role_within_their_modules()
    {
        var inside = await factory.CreateCustomRoleAsync(null, "products", "reports");
        var outside = await factory.CreateCustomRoleAsync(null, "products", "system_config"); // a stale grant: it grants nothing, so it never counts
        var owner = await factory.ClientAsync(Roles.Owner);

        var names = await NamesAsync(owner);

        Assert.Equal([Roles.Staff, Roles.Investor], names.Take(2));
        Assert.Contains(inside, names);
        Assert.Contains(outside, names);
        Assert.DoesNotContain(Roles.Owner, names);
        Assert.DoesNotContain(Roles.SuperAdmin, names);
    }

    [Fact]
    public async Task A_role_beyond_the_callers_modules_is_not_offered_and_cannot_be_given()
    {
        // Only Owner and SuperAdmin can hold the Users module, so a role goes beyond the caller only once the Owner has lost a module.
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var bossRole = await factory.CreateCustomRoleAsync(null, "products", "reports");
        var owner = await factory.ClientAsync(Roles.Owner);
        try
        {
            await RolesApi.SetAsync(superAdmin, Roles.Owner, "dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "users");

            var names = await NamesAsync(owner);

            Assert.DoesNotContain(bossRole, names);
            var refused = await owner.PostJsonAsync("/api/admin/users",
                new CreateUserRequest("boss" + Guid.NewGuid().ToString("N")[..8], "Bob Boss", "Passw0rd!test", bossRole));
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal(["That role is not available to you."], (await SettingsApi.ErrorsAsync(refused))["role"]);
        }
        finally
        {
            await RolesApi.SetAsync(superAdmin, Roles.Owner, "dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "reports", "users", "audit");
        }

        var created = await superAdmin.PostJsonAsync("/api/admin/users",
            new CreateUserRequest("boss" + Guid.NewGuid().ToString("N")[..8], "Bob Boss", "Passw0rd!test", bossRole));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }
}
