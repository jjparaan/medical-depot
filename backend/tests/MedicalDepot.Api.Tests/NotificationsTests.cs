using System.Net;
using MedicalDepot.Application.Notifications;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

public class NotificationsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<NotificationsDto> GetAsync(HttpClient client) =>
        await (await client.GetAsync("/api/notifications")).ReadAsAsync<NotificationsDto>();

    [Fact]
    public async Task Anonymous_callers_get_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/notifications")).StatusCode);
    }

    [Fact]
    public async Task Staff_see_stock_and_follow_up_groups_but_an_investor_sees_none()
    {
        var staff = await GetAsync(await factory.ClientAsync(Roles.Staff));
        var investor = await GetAsync(await factory.ClientAsync(Roles.Investor));

        Assert.NotNull(staff.Expired);
        Assert.NotNull(staff.ExpiringSoon);
        Assert.NotNull(staff.LowStock);
        Assert.NotNull(staff.FollowUpsDue);
        Assert.Equal(90, staff.ExpiryAlertDays);
        Assert.Null(investor.Expired);
        Assert.Null(investor.ExpiringSoon);
        Assert.Null(investor.LowStock);
        Assert.Null(investor.FollowUpsDue);
    }

    [Fact]
    public async Task The_counts_follow_the_data()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var before = await GetAsync(owner);
        var product = await BatchSupport.TrackedProductAsync(owner);
        await BatchSupport.ReceiveAsync(owner, product.Id, 2, "SOON", BatchSupport.Today.AddDays(5));

        var after = await GetAsync(owner);

        Assert.Equal(before.ExpiringSoon + 1, after.ExpiringSoon);
        Assert.Equal(before.Expired, after.Expired);
    }
}
