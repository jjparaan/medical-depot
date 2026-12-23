using System.Net;
using MedicalDepot.Application.Notifications;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>The bell's list: who sees which kinds, and the numbers each item carries (the front end writes the sentence).</summary>
public class NotificationsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => BatchSupport.Today;

    private static async Task<NotificationsDto> GetAsync(HttpClient client) =>
        await (await client.GetAsync("/api/notifications")).ReadAsAsync<NotificationsDto>();

    [Fact]
    public async Task Anonymous_callers_get_401_on_every_notification_route()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostJsonAsync("/api/notifications/read",
            new { items = new[] { new { kind = NotificationKinds.LowStock, subjectId = Guid.NewGuid() } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/notifications/read-all", null)).StatusCode);
    }

    [Fact]
    public async Task Each_item_carries_the_numbers_its_text_needs()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff); // reorder level 10
        await BatchSupport.ReceiveAsync(staff, product.Id, 4, "OLD", Today.AddDays(10));
        await BatchSupport.ReceiveAsync(staff, product.Id, 3, "TODAY", Today);
        await BatchSupport.ReceiveAsync(staff, product.Id, 2, "SOON", Today.AddDays(5));
        var batches = await BatchSupport.BatchesAsync(staff, product.Id);
        var old = batches.Single(b => b.LotNumber == "OLD");
        await BatchSupport.SetExpiryAsync(staff, product.Id, old, Today.AddDays(-3));
        var todayId = batches.Single(b => b.LotNumber == "TODAY").Id;
        var soonId = batches.Single(b => b.LotNumber == "SOON").Id;
        var (inquiryId, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);
        await BatchSupport.SetFollowUpAsync(factory, inquiryId, Today.AddDays(-2));

        var list = await GetAsync(staff);

        Assert.Equal(new NotificationItem(NotificationKinds.BatchExpired, old.Id, false, product.Id, product.Name, "OLD", 3, 4, null, null),
            Assert.Single(list.Items, i => i.SubjectId == old.Id));
        Assert.Equal(new NotificationItem(NotificationKinds.BatchSoon, todayId, false, product.Id, product.Name, "TODAY", 0, 3, null, null),
            Assert.Single(list.Items, i => i.SubjectId == todayId));
        Assert.Equal(new NotificationItem(NotificationKinds.BatchSoon, soonId, false, product.Id, product.Name, "SOON", 5, 2, null, null),
            Assert.Single(list.Items, i => i.SubjectId == soonId));
        // 9 units on hand against a reorder level of 10.
        Assert.Equal(new NotificationItem(NotificationKinds.LowStock, product.Id, false, product.Id, product.Name, null, null, 9, 10, null),
            Assert.Single(list.Items, i => i.SubjectId == product.Id));
        Assert.Equal(new NotificationItem(NotificationKinds.FollowUp, inquiryId, false, null, null, null, 2, null, null, "Maria Santos"),
            Assert.Single(list.Items, i => i.Kind == NotificationKinds.FollowUp && i.SubjectId == inquiryId));
        // The same inquiry is also still New.
        Assert.Equal(new NotificationItem(NotificationKinds.NewInquiry, inquiryId, false, null, null, null, null, null, null, "Maria Santos"),
            Assert.Single(list.Items, i => i.Kind == NotificationKinds.NewInquiry && i.SubjectId == inquiryId));
        Assert.Equal(list.Items.Count, list.TotalCount);
        Assert.Equal(list.TotalCount, list.UnreadCount);
    }

    [Fact]
    public async Task An_inquiry_is_announced_only_while_it_is_New_and_the_newest_comes_first()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(owner);
        var (older, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);
        var (newer, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);

        var before = await GetAsync(owner);
        Assert.Equal([newer, older], before.Items
            .Where(i => i.Kind == NotificationKinds.NewInquiry && (i.SubjectId == older || i.SubjectId == newer))
            .Select(i => i.SubjectId));
        Assert.Equal(NotificationKinds.NewInquiry, before.Items[0].Kind);

        await factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == older)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InquiryStatus.Contacted)));
        await factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == newer)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InquiryStatus.Closed)));

        var after = await GetAsync(owner);
        Assert.DoesNotContain(after.Items, i => i.Kind == NotificationKinds.NewInquiry && (i.SubjectId == older || i.SubjectId == newer));
    }

    [Fact]
    public async Task An_investor_gets_an_empty_list_and_an_inquiries_only_role_gets_only_the_inquiry_kinds()
    {
        var investor = await GetAsync(await factory.ClientAsync(Roles.Investor));
        Assert.Empty(investor.Items);
        Assert.Equal(0, investor.UnreadCount);
        Assert.Equal(0, investor.TotalCount);

        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(owner); // no stock: low stock
        var (inquiryId, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);
        await BatchSupport.SetFollowUpAsync(factory, inquiryId, Today);
        var role = await factory.CreateCustomRoleAsync(null, Permissions.Inquiries);

        var callBack = await GetAsync(await factory.ClientAsync(role));

        Assert.NotEmpty(callBack.Items);
        Assert.All(callBack.Items, i => Assert.Contains(i.Kind, new[] { NotificationKinds.NewInquiry, NotificationKinds.FollowUp }));
        Assert.Contains(callBack.Items, i => i.Kind == NotificationKinds.FollowUp && i.SubjectId == inquiryId && i.Days == 0 && i.CustomerName == "Maria Santos");
        Assert.Contains(callBack.Items, i => i.Kind == NotificationKinds.NewInquiry && i.SubjectId == inquiryId);
    }
}
