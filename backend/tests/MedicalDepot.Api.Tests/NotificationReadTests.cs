using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Notifications;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Notifications;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// The per-person read state of the bell (spec "Notification read state"). Every test reads as a fresh user, so read records
/// never leak between tests; items are found by their own subject ids because the class shares one database.
/// ReadAt is moved into the past straight in the database instead of freezing the clock.
/// </summary>
public class NotificationReadTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string ListUrl = "/api/notifications";
    private const string ReadUrl = "/api/notifications/read";
    private const string ReadAllUrl = "/api/notifications/read-all";
    private static DateOnly Today => BatchSupport.Today;

    /// <summary>A fresh, signed-in user of <paramref name="role"/> and their id.</summary>
    private async Task<(HttpClient Client, string UserId)> UserAsync(string role = Roles.Staff)
    {
        var username = await factory.CreateUserAsync(role);
        var client = factory.CreateClient();
        var response = await client.PostJsonAsync("/api/auth/login", new { username, password = ApiFactory.Password });
        response.EnsureSuccessStatusCode();
        var login = await response.ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return (client, login.Id);
    }

    private static async Task<NotificationsDto> ListAsync(HttpClient client) =>
        await (await client.GetAsync(ListUrl)).ReadAsAsync<NotificationsDto>();

    private static async Task ReadAsync(HttpClient client, params (string Kind, Guid SubjectId)[] items)
    {
        var response = await client.PostJsonAsync(ReadUrl, new { items = items.Select(i => new { kind = i.Kind, subjectId = i.SubjectId }) });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static NotificationItem? Find(NotificationsDto list, string kind, Guid subjectId) =>
        list.Items.SingleOrDefault(i => i.Kind == kind && i.SubjectId == subjectId);

    /// <summary>A product with no stock and a reorder level of 10: a low-stock notification.</summary>
    private async Task<Guid> LowStockProductAsync()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var category = await TestData.CreateCategoryAsync(owner);
        return (await TestData.CreateProductAsync(owner, TestData.Product(category.Id))).Id;
    }

    private Task<List<NotificationRead>> RecordsAsync(string userId) =>
        factory.WithDbAsync(db => db.NotificationReads.AsNoTracking().Where(r => r.UserId == userId).ToListAsync());

    private Task SetReadAtAsync(string userId, Guid subjectId, DateTimeOffset at) =>
        factory.WithDbAsync(db => db.NotificationReads.Where(r => r.UserId == userId && r.SubjectId == subjectId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ReadAt, at)));

    private static async Task<string[]> ErrorsAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    [Fact]
    public async Task A_new_item_is_unread_and_reading_it_marks_only_it_and_only_for_that_person()
    {
        var (alice, _) = await UserAsync();
        var (bob, _) = await UserAsync();
        var first = await LowStockProductAsync();
        var second = await LowStockProductAsync();
        var before = await ListAsync(alice);
        Assert.False(Find(before, NotificationKinds.LowStock, first)!.Read);
        Assert.Equal(before.TotalCount, before.UnreadCount); // a new user has read nothing

        await ReadAsync(alice, (NotificationKinds.LowStock, first));

        var after = await ListAsync(alice);
        Assert.True(Find(after, NotificationKinds.LowStock, first)!.Read);
        Assert.False(Find(after, NotificationKinds.LowStock, second)!.Read);
        Assert.Equal(before.UnreadCount - 1, after.UnreadCount);
        Assert.Equal(before.TotalCount, after.TotalCount);
        Assert.False(Find(await ListAsync(bob), NotificationKinds.LowStock, first)!.Read);
    }

    [Fact]
    public async Task A_read_item_stays_for_the_retention_hours_then_is_hidden_for_good()
    {
        var (alice, aliceId) = await UserAsync();
        var oldRead = await LowStockProductAsync();
        var newRead = await LowStockProductAsync();
        await ReadAsync(alice, (NotificationKinds.LowStock, oldRead), (NotificationKinds.LowStock, newRead));
        await SetReadAtAsync(aliceId, oldRead, DateTimeOffset.UtcNow.AddHours(-2));
        await SetReadAtAsync(aliceId, newRead, DateTimeOffset.UtcNow.AddMinutes(-30));
        Assert.True(Find(await ListAsync(alice), NotificationKinds.LowStock, oldRead)!.Read); // 2 hours is inside the default 48

        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        await using var restore = await SettingsApi.OverrideAsync(superAdmin, SettingNames.NotificationReadRetentionHours, "1");

        var hidden = await ListAsync(alice); // the new setting applies to what was already read
        Assert.Null(Find(hidden, NotificationKinds.LowStock, oldRead));
        Assert.True(Find(hidden, NotificationKinds.LowStock, newRead)!.Read); // 30 minutes is inside 1 hour
        Assert.Equal(HttpStatusCode.NoContent, (await alice.PostAsync(ReadAllUrl, null)).StatusCode);
        await ReadAsync(alice, (NotificationKinds.LowStock, oldRead));
        Assert.Null(Find(await ListAsync(alice), NotificationKinds.LowStock, oldRead)); // stays hidden while the problem lasts
        Assert.Single(await RecordsAsync(aliceId), r => r.SubjectId == oldRead); // the record is kept as the marker
    }

    [Fact]
    public async Task A_fixed_problem_disappears_with_its_record_and_a_recurrence_is_unread()
    {
        var (alice, aliceId) = await UserAsync();
        var readOne = await LowStockProductAsync();
        var unreadOne = await LowStockProductAsync();
        await ReadAsync(alice, (NotificationKinds.LowStock, readOne));

        await TestData.AddStockAsync(factory, readOne, 20); // above the reorder level of 10
        await TestData.AddStockAsync(factory, unreadOne, 20);
        var fixedList = await ListAsync(alice);

        Assert.Null(Find(fixedList, NotificationKinds.LowStock, readOne));
        Assert.Null(Find(fixedList, NotificationKinds.LowStock, unreadOne));
        Assert.DoesNotContain(await RecordsAsync(aliceId), r => r.SubjectId == readOne);

        await TestData.AddStockAsync(factory, readOne, -15, StockReason.Adjustment); // 5 left: low again
        var recurred = Find(await ListAsync(alice), NotificationKinds.LowStock, readOne);

        Assert.NotNull(recurred);
        Assert.False(recurred.Read);
        Assert.Equal(5, recurred.Quantity);
    }

    [Fact]
    public async Task A_fixed_problem_clears_everyones_records_when_anyone_loads_the_bell_so_a_recurrence_is_new_for_all()
    {
        var (alice, aliceId) = await UserAsync();
        var (bob, _) = await UserAsync();
        var product = await LowStockProductAsync();
        await ReadAsync(alice, (NotificationKinds.LowStock, product));
        await TestData.AddStockAsync(factory, product, 20); // fixed while Alice is away
        Assert.Single(await RecordsAsync(aliceId), r => r.SubjectId == product);

        await ListAsync(bob); // someone else opens the bell

        Assert.DoesNotContain(await RecordsAsync(aliceId), r => r.SubjectId == product);
        await TestData.AddStockAsync(factory, product, -15, StockReason.Adjustment); // low again before Alice looks
        var recurred = Find(await ListAsync(alice), NotificationKinds.LowStock, product);
        Assert.NotNull(recurred);
        Assert.False(recurred.Read);
    }

    [Fact]
    public async Task Records_of_kinds_the_caller_may_not_see_are_never_cleared_by_their_list()
    {
        var (alice, aliceId) = await UserAsync();
        var product = await LowStockProductAsync();
        await ReadAsync(alice, (NotificationKinds.LowStock, product));
        await TestData.AddStockAsync(factory, product, 20); // cleared, but only a products reader computes low stock
        var role = await factory.CreateCustomRoleAsync(null, Permissions.Inquiries);
        var (inquiriesOnly, _) = await UserAsync(role);

        await ListAsync(inquiriesOnly);

        Assert.Single(await RecordsAsync(aliceId), r => r.SubjectId == product); // untouched

        await ListAsync(alice); // someone who computes low stock clears it
        Assert.DoesNotContain(await RecordsAsync(aliceId), r => r.SubjectId == product);
    }

    [Fact]
    public async Task Mark_all_marks_every_unread_item_the_user_may_see_and_nothing_else()
    {
        var product = await LowStockProductAsync();
        var (inquiryId, _) = await BatchSupport.InquiryForAsync(factory, product, 1);
        await BatchSupport.SetFollowUpAsync(factory, inquiryId, Today);
        var role = await factory.CreateCustomRoleAsync(null, Permissions.Inquiries);
        var (caller, callerId) = await UserAsync(role);
        var (staff, _) = await UserAsync();

        var response = await caller.PostAsync(ReadAllUrl, null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var records = await RecordsAsync(callerId);
        Assert.Contains(records, r => r.Kind == NotificationKinds.FollowUp && r.SubjectId == inquiryId);
        Assert.Contains(records, r => r.Kind == NotificationKinds.NewInquiry && r.SubjectId == inquiryId);
        Assert.All(records, r => Assert.Contains(r.Kind, new[] { NotificationKinds.NewInquiry, NotificationKinds.FollowUp }));
        var list = await ListAsync(caller);
        Assert.Equal(0, list.UnreadCount);
        Assert.All(list.Items, i => Assert.True(i.Read));
        Assert.False(Find(await ListAsync(staff), NotificationKinds.FollowUp, inquiryId)!.Read); // per person
    }

    [Fact]
    public async Task Items_outside_the_users_permissions_or_not_live_are_ignored()
    {
        var product = await LowStockProductAsync();
        var role = await factory.CreateCustomRoleAsync(null, Permissions.Inquiries);
        var (caller, callerId) = await UserAsync(role);
        var (staff, staffId) = await UserAsync();

        await ReadAsync(caller, (NotificationKinds.LowStock, product)); // live, but not this user's to see
        await ReadAsync(staff, (NotificationKinds.BatchExpired, product), (NotificationKinds.FollowUp, Guid.NewGuid())); // not live

        Assert.Empty(await RecordsAsync(callerId));
        Assert.Empty(await RecordsAsync(staffId));
    }

    [Fact]
    public async Task Reading_again_keeps_the_first_ReadAt()
    {
        var (alice, aliceId) = await UserAsync();
        var product = await LowStockProductAsync();
        await ReadAsync(alice, (NotificationKinds.LowStock, product));
        var first = DateTimeOffset.UtcNow.AddMinutes(-30);
        await SetReadAtAsync(aliceId, product, first);

        await ReadAsync(alice, (NotificationKinds.LowStock, product), (NotificationKinds.LowStock, product)); // a duplicate in one call too
        Assert.Equal(HttpStatusCode.NoContent, (await alice.PostAsync(ReadAllUrl, null)).StatusCode);

        var record = Assert.Single(await RecordsAsync(aliceId), r => r.SubjectId == product);
        Assert.True((record.ReadAt - first).Duration() < TimeSpan.FromMilliseconds(1), $"ReadAt moved to {record.ReadAt:O}");
    }

    [Fact]
    public async Task An_empty_oversized_or_unknown_kind_request_is_a_400()
    {
        var (alice, aliceId) = await UserAsync();

        var empty = await alice.PostJsonAsync(ReadUrl, new { items = Array.Empty<object>() });
        var missing = await alice.PostJsonAsync(ReadUrl, new { });
        var tooMany = await alice.PostJsonAsync(ReadUrl,
            new { items = Enumerable.Range(0, 101).Select(_ => new { kind = NotificationKinds.LowStock, subjectId = Guid.NewGuid() }) });
        var unknown = await alice.PostJsonAsync(ReadUrl, new
        {
            items = new[] { new { kind = NotificationKinds.LowStock, subjectId = Guid.NewGuid() }, new { kind = "sale", subjectId = Guid.NewGuid() } },
        });

        Assert.Equal(["Choose at least one notification."], await ErrorsAsync(empty, "items"));
        Assert.Equal(["Choose at least one notification."], await ErrorsAsync(missing, "items"));
        Assert.Equal(["Mark at most 100 notifications at a time."], await ErrorsAsync(tooMany, "items"));
        Assert.Equal(["Unknown notification kind."], await ErrorsAsync(unknown, "items[1].kind"));
        Assert.Empty(await RecordsAsync(aliceId));
    }

    [Fact]
    public async Task Unread_items_come_first_then_read_each_by_kind_and_then_by_urgency()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(owner);
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "E-OLD", Today.AddDays(30));
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "E-NEW", Today.AddDays(31));
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "S-LATE", Today.AddDays(20));
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "S-EARLY", Today.AddDays(3));
        var batches = await BatchSupport.BatchesAsync(owner, product.Id);
        Guid Id(string lot) => batches.Single(b => b.LotNumber == lot).Id;
        await BatchSupport.SetExpiryAsync(owner, product.Id, batches.Single(b => b.LotNumber == "E-OLD"), Today.AddDays(-9));
        await BatchSupport.SetExpiryAsync(owner, product.Id, batches.Single(b => b.LotNumber == "E-NEW"), Today.AddDays(-1));
        var (older, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);
        var (newer, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);
        await BatchSupport.SetFollowUpAsync(factory, older, Today.AddDays(-4));
        await BatchSupport.SetFollowUpAsync(factory, newer, Today);
        var (alice, _) = await UserAsync();
        await ReadAsync(alice, (NotificationKinds.BatchSoon, Id("S-EARLY")));

        var list = await ListAsync(alice);

        var mine = new Dictionary<(string, Guid), string>
        {
            [(NotificationKinds.NewInquiry, older)] = "new older",
            [(NotificationKinds.NewInquiry, newer)] = "new newer",
            [(NotificationKinds.BatchExpired, Id("E-OLD"))] = "expired 9",
            [(NotificationKinds.BatchExpired, Id("E-NEW"))] = "expired 1",
            [(NotificationKinds.BatchSoon, Id("S-EARLY"))] = "soon 3 (read)",
            [(NotificationKinds.BatchSoon, Id("S-LATE"))] = "soon 20",
            [(NotificationKinds.LowStock, product.Id)] = "low",
            [(NotificationKinds.FollowUp, older)] = "follow-up 4",
            [(NotificationKinds.FollowUp, newer)] = "follow-up 0",
        };
        Assert.Equal(
            ["new newer", "new older", "expired 9", "expired 1", "soon 20", "low", "follow-up 4", "follow-up 0", "soon 3 (read)"],
            list.Items.Where(i => mine.ContainsKey((i.Kind, i.SubjectId))).Select(i => mine[(i.Kind, i.SubjectId)]));
        // The whole list keeps the rule too: unread before read, and the kinds in order within each half.
        var rank = NotificationKinds.All.ToList();
        var keys = list.Items.Select(i => (i.Read ? 1 : 0, rank.IndexOf(i.Kind))).ToList();
        Assert.Equal(keys.Order(), keys);
    }

    [Fact]
    public async Task At_most_50_items_come_back_while_the_counts_cover_everything()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var category = await TestData.CreateCategoryAsync(owner);
        var ids = new List<Guid>();
        await factory.WithDbAsync(async db =>
        {
            for (var n = 0; n < 60; n++)
            {
                var sku = TestData.NewSku();
                var product = new Product
                {
                    Sku = sku, Name = $"Cap {sku}", Slug = sku.ToLowerInvariant(), CategoryId = category.Id,
                    ProductType = ProductType.Pharmacy, Price = 1m, CostPrice = 1m, ReorderLevel = 10,
                    CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
                };
                db.Products.Add(product);
                ids.Add(product.Id);
            }
            await db.SaveChangesAsync();
        });
        try
        {
            var (alice, _) = await UserAsync();

            var list = await ListAsync(alice);

            Assert.Equal(GetNotifications.MaxItems, list.Items.Count);
            Assert.True(list.TotalCount >= 60, $"TotalCount was {list.TotalCount}");
            Assert.Equal(list.TotalCount, list.UnreadCount);

            await ReadAsync(alice, (NotificationKinds.LowStock, ids[^1])); // past the first 50 is still readable
            var after = await ListAsync(alice);
            Assert.Equal(list.TotalCount, after.TotalCount);
            Assert.Equal(list.UnreadCount - 1, after.UnreadCount);
        }
        finally
        {
            // Sixty low-stock products would push the other tests' items past the cap.
            await factory.WithDbAsync(db => db.NotificationReads.Where(r => ids.Contains(r.SubjectId)).ExecuteDeleteAsync());
            await factory.WithDbAsync(db => db.Products.Where(p => ids.Contains(p.Id)).ExecuteDeleteAsync());
        }
    }

    [Fact]
    public async Task A_batch_that_passes_its_expiry_date_becomes_a_new_unread_item()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(owner);
        await BatchSupport.ReceiveAsync(owner, product.Id, 2, "TURN", Today.AddDays(5));
        var batch = (await BatchSupport.BatchesAsync(owner, product.Id)).Single();
        var (alice, aliceId) = await UserAsync();
        await ReadAsync(alice, (NotificationKinds.BatchSoon, batch.Id));
        Assert.True(Find(await ListAsync(alice), NotificationKinds.BatchSoon, batch.Id)!.Read);

        await BatchSupport.SetExpiryAsync(owner, product.Id, batch, Today.AddDays(-1));
        var list = await ListAsync(alice);

        Assert.Null(Find(list, NotificationKinds.BatchSoon, batch.Id));
        var expired = Find(list, NotificationKinds.BatchExpired, batch.Id);
        Assert.NotNull(expired);
        Assert.False(expired.Read);
        Assert.Equal(1, expired.Days);
        Assert.DoesNotContain(await RecordsAsync(aliceId), r => r.SubjectId == batch.Id); // the batch-soon record went with its problem
    }

    [Fact]
    public async Task Reading_is_not_audited()
    {
        var (alice, _) = await UserAsync();
        var product = await LowStockProductAsync();
        var before = await factory.WithDbAsync(db => db.AuditEntries.CountAsync());

        await ReadAsync(alice, (NotificationKinds.LowStock, product));
        Assert.Equal(HttpStatusCode.NoContent, (await alice.PostAsync(ReadAllUrl, null)).StatusCode);

        Assert.Equal(before, await factory.WithDbAsync(db => db.AuditEntries.CountAsync()));
    }
}
