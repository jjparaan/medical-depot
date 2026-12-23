using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

public class UserEscalationApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<UserDto> FindAsync(HttpClient client, string username) =>
        (await (await client.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>()).Single(u => u.Username == username);

    [Fact]
    public async Task An_account_on_a_role_with_more_access_than_the_caller_cannot_be_managed()
    {
        // Only Owner and SuperAdmin hold the Users module, so a role goes beyond the caller only once the Owner has lost a module.
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var bossRole = await factory.CreateCustomRoleAsync(null, "products", "reports");
        var helperRole = await factory.CreateCustomRoleAsync(null, "products");
        var owner = await factory.ClientAsync(Roles.Owner);
        var boss = await factory.CreateUserAsync(bossRole);
        var helper = await factory.CreateUserAsync(helperRole);
        try
        {
            await RolesApi.SetAsync(superAdmin, Roles.Owner, "dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "users");

            var bossAccount = await FindAsync(owner, boss);
            var helperAccount = await FindAsync(owner, helper);

            Assert.False(bossAccount.CanManage);
            Assert.True(helperAccount.CanManage);

            var update = await owner.PutJsonAsync($"/api/admin/users/{bossAccount.Id}", new UpdateUserRequest("Bob", bossRole, false));
            Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
            Assert.Equal("That account has more access than you.", (await update.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
            Assert.Equal(HttpStatusCode.Forbidden,
                (await owner.PostJsonAsync($"/api/admin/users/{bossAccount.Id}/password", new ResetUserPasswordRequest("Brand-new-1!"))).StatusCode);
        }
        finally
        {
            await RolesApi.SetAsync(superAdmin, Roles.Owner, "dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "reports", "users", "audit");
        }

        Assert.True((await FindAsync(owner, boss)).CanManage); // with every module back, the owner holds all the boss role uses
    }
}
