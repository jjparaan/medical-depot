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
        var clerkRole = await factory.CreateCustomRoleAsync(null, "users", "products");
        var bossRole = await factory.CreateCustomRoleAsync(null, "products", "reports");
        var helperRole = await factory.CreateCustomRoleAsync(null, "products");
        var clerk = await factory.ClientAsync(clerkRole);
        var boss = await factory.CreateUserAsync(bossRole);
        var helper = await factory.CreateUserAsync(helperRole);

        var bossAccount = await FindAsync(clerk, boss);
        var helperAccount = await FindAsync(clerk, helper);

        Assert.False(bossAccount.CanManage);
        Assert.True(helperAccount.CanManage);

        var update = await clerk.PutJsonAsync($"/api/admin/users/{bossAccount.Id}", new UpdateUserRequest("Bob", bossRole, false));
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal("That account has more access than you.", (await update.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.Forbidden,
            (await clerk.PostJsonAsync($"/api/admin/users/{bossAccount.Id}/password", new ResetUserPasswordRequest("Brand-new-1!"))).StatusCode);

        var owner = await factory.ClientAsync(Roles.Owner);
        Assert.True((await FindAsync(owner, boss)).CanManage); // the owner holds every module the boss role uses
    }
}
