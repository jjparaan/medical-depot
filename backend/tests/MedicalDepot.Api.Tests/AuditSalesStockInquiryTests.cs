using System.Globalization;
using System.Net;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Application.Reports;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// The audit entries that sales, manual stock movements and inquiry actions write: the exact code, summary, target, actor and
/// changes, and that a refused or failed action leaves nothing behind. The class shares one database, so a test narrows to
/// its own entries by target id, or compares counts of an area before and after (tests in a class run one at a time).
/// </summary>
public class AuditSalesStockInquiryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string SaleUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/sale";
    private static string VoidUrl(Guid saleId) => $"/api/admin/sales/{saleId}/void";
    private static string StockUrl(Guid productId) => $"/api/admin/products/{productId}/stock-movements";
    private static string StatusUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/status";
    private const string BulkStatusUrl = "/api/admin/inquiries/status";
    private static string FollowUpUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/follow-up";
    private static string NoteUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/notes";

    private static DateOnly Today => PhilippineTime.DateOf(DateTimeOffset.UtcNow);

    private async Task<List<AuditEntry>> EntriesForAsync(Guid targetId)
    {
        var id = targetId.ToString();
        return await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().Where(a => a.TargetId == id).OrderBy(a => a.At).ToListAsync());
    }

    private Task<int> CountAsync(string area) =>
        factory.WithDbAsync(db => db.AuditEntries.CountAsync(a => a.Area == area));

    private static async Task<MeResponse> MeAsync(HttpClient client) =>
        await (await client.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>();

    private static void AssertActor(AuditEntry entry, MeResponse me)
    {
        Assert.Equal(me.Id, entry.ActorId);
        Assert.Equal(me.FullName, entry.ActorName);
    }

    /// <summary>An inquiry for a customer, inserted straight into the database (no products needed).</summary>
    private async Task<Guid> InquiryAsync(string customer, InquiryStatus status = InquiryStatus.New, DateTimeOffset? createdAt = null)
    {
        var inquiry = new Inquiry
        {
            CustomerName = customer,
            Phone = "0917 123 4567",
            Status = status,
            CreatedAt = createdAt ?? DateTimeOffset.UtcNow,
        };
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });
        return inquiry.Id;
    }

    private async Task<(Guid InquiryId, Guid ItemId, Guid ProductId, SaleDto Sale)> SellAsync(HttpClient staff, int quantity = 2)
    {
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 10));
        var response = await staff.PostJsonAsync(SaleUrl(inquiryId),
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, quantity, 6.00m)], PaymentMethod: "Cash"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (inquiryId, lines[0].ItemId, lines[0].Product.Id, await response.ReadAsAsync<SaleDto>());
    }

    // ---- sales ----

    [Theory]
    [InlineData(Roles.Staff)]
    [InlineData(Roles.Owner)]
    public async Task Recording_a_sale_writes_one_entry_by_the_signed_in_user(string role)
    {
        var client = await factory.ClientAsync(role);
        var me = await MeAsync(client);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 300));

        var response = await client.PostJsonAsync(SaleUrl(inquiryId),
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 200, 6.25m)], PaymentMethod: "Cash"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.ReadAsAsync<SaleDto>();
        var entry = Assert.Single(await EntriesForAsync(sale.Id));
        Assert.Equal((AuditAreas.Sales, "sale.recorded"), (entry.Area, entry.Action));
        Assert.Equal("Recorded a sale of ₱1,250.00 to Maria Santos", entry.Summary);
        Assert.Equal(("Sale", sale.Id.ToString(), "Maria Santos"), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Empty(entry.Changes);
        AssertActor(entry, me);
        Assert.True(entry.At > DateTimeOffset.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task Voiding_a_sale_adds_one_entry_and_leaves_the_recorded_entry_alone()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var ownerMe = await MeAsync(owner);
        var (_, _, _, sale) = await SellAsync(staff);

        var response = await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Wrong customer"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = await EntriesForAsync(sale.Id);
        Assert.Equal(2, entries.Count);
        Assert.Single(entries, e => e.Action == "sale.recorded");
        var voided = Assert.Single(entries, e => e.Action == "sale.voided");
        Assert.Equal(AuditAreas.Sales, voided.Area);
        Assert.Equal("Voided the sale to Maria Santos: Wrong customer", voided.Summary);
        Assert.Equal(("Sale", sale.Id.ToString(), "Maria Santos"), (voided.TargetType, voided.TargetId, voided.TargetLabel));
        AssertActor(voided, ownerMe);
    }

    [Fact]
    public async Task Voiding_a_sale_trims_the_reason_in_the_summary()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var (_, _, _, sale) = await SellAsync(staff);

        (await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("  Mistake  "))).EnsureSuccessStatusCode();

        Assert.Equal("Voided the sale to Maria Santos: Mistake", Assert.Single(await EntriesForAsync(sale.Id), e => e.Action == "sale.voided").Summary);
    }

    [Fact]
    public async Task A_sale_that_is_refused_for_stock_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 5, Stock: 1));
        var before = await CountAsync(AuditAreas.Sales) + await CountAsync(AuditAreas.Inquiries);

        var response = await staff.PostJsonAsync(SaleUrl(inquiryId),
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 5, 6.00m)], PaymentMethod: "Cash"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Sales) + await CountAsync(AuditAreas.Inquiries));
    }

    [Fact]
    public async Task A_sale_that_fails_while_saving_leaves_no_entry_and_no_change()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 10));
        var productId = lines[0].Product.Id;
        var before = await CountAsync(AuditAreas.Sales);

        // Arrange a failure after the entry has been added: the database refuses the Sold movement of this product.
        await factory.WithDbAsync(async db =>
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE OR REPLACE FUNCTION audit_test_refuse_movement() RETURNS trigger AS $$
                BEGIN RAISE EXCEPTION 'refused by the audit atomicity test'; END;
                $$ LANGUAGE plpgsql
                """);
            await db.Database.ExecuteSqlRawAsync(
                $"""
                CREATE TRIGGER audit_test_refuse_movement BEFORE INSERT ON "StockMovements"
                FOR EACH ROW WHEN (NEW."ProductId" = '{productId}') EXECUTE FUNCTION audit_test_refuse_movement()
                """);
        });
        try
        {
            var response = await staff.PostJsonAsync(SaleUrl(inquiryId),
                new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 2, 6.00m)], PaymentMethod: "Cash"));

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        }
        finally
        {
            await factory.WithDbAsync(async db =>
            {
                await db.Database.ExecuteSqlRawAsync("""DROP TRIGGER IF EXISTS audit_test_refuse_movement ON "StockMovements" """);
                await db.Database.ExecuteSqlRawAsync("DROP FUNCTION IF EXISTS audit_test_refuse_movement()");
            });
        }

        Assert.Equal(before, await CountAsync(AuditAreas.Sales));
        Assert.Equal(10, await SalesSupport.OnHandAsync(staff, productId));
        Assert.Empty(await factory.WithDbAsync(db => db.Sales.Where(s => s.InquiryId == inquiryId).ToListAsync()));
    }

    [Fact]
    public async Task Selling_the_same_inquiry_twice_at_once_records_one_entry()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 10));
        var body = new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 1, 6.00m)], PaymentMethod: "Cash");

        var responses = await Task.WhenAll(staff.PostJsonAsync(SaleUrl(inquiryId), body), staff.PostJsonAsync(SaleUrl(inquiryId), body));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var saleId = await factory.WithDbAsync(db => db.Sales.Where(s => s.InquiryId == inquiryId).Select(s => s.Id).SingleAsync());
        Assert.Single(await EntriesForAsync(saleId));
    }

    [Fact]
    public async Task A_refused_void_adds_no_entry()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var (_, _, _, sale) = await SellAsync(staff);
        (await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("First"))).EnsureSuccessStatusCode();
        var before = await CountAsync(AuditAreas.Sales);

        var twice = await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Second"));
        var unknown = await owner.PostJsonAsync(VoidUrl(Guid.NewGuid()), new VoidSaleRequest("Mistake"));
        var blank = await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest(" "));

        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Sales));
        Assert.Single(await EntriesForAsync(sale.Id), e => e.Action == "sale.voided");
    }

    // ---- stock ----

    private async Task<(HttpClient Staff, Product Product)> ProductWithStockAsync(int onHand)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var created = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = "Vitamin C" });
        if (onHand > 0) await TestData.AddStockAsync(factory, created.Id, onHand);
        var product = await factory.WithDbAsync(db => db.Products.AsNoTracking().SingleAsync(p => p.Id == created.Id));
        return (staff, product);
    }

    [Theory]
    [InlineData(Roles.Staff)]
    [InlineData(Roles.Owner)]
    public async Task A_manual_stock_movement_writes_one_entry_with_the_stock_before_and_after(string role)
    {
        var (_, product) = await ProductWithStockAsync(5);
        var client = await factory.ClientAsync(role);
        var me = await MeAsync(client);

        var received = await client.PostJsonAsync(StockUrl(product.Id), new StockMovementRequest(20, StockReason.Received, "Delivery 12"));
        var expired = await client.PostJsonAsync(StockUrl(product.Id), new StockMovementRequest(-3, StockReason.Expired, null));

        Assert.Equal(HttpStatusCode.Created, received.StatusCode);
        Assert.Equal(HttpStatusCode.Created, expired.StatusCode);
        // The product's own "product.created" entry shares its target id; only the stock entries are under test here.
        var entries = (await EntriesForAsync(product.Id)).Where(e => e.Area == AuditAreas.Stock).ToList();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e =>
        {
            Assert.Equal((AuditAreas.Stock, "stock.moved"), (e.Area, e.Action));
            Assert.Equal(("Product", product.Id.ToString(), "Vitamin C"), (e.TargetType, e.TargetId, e.TargetLabel));
            AssertActor(e, me);
        });
        Assert.Equal("Received: +20 × Vitamin C", entries[0].Summary);
        Assert.Equal([new AuditChange("Stock on hand", "5", "25")], entries[0].Changes);
        Assert.Equal("Expired: -3 × Vitamin C", entries[1].Summary);
        Assert.Equal([new AuditChange("Stock on hand", "25", "22")], entries[1].Changes);
    }

    [Fact]
    public async Task A_refused_stock_movement_adds_no_entry()
    {
        var (staff, product) = await ProductWithStockAsync(2);
        var before = await CountAsync(AuditAreas.Stock);

        var tooMany = await staff.PostJsonAsync(StockUrl(product.Id), new StockMovementRequest(-3, StockReason.Sold, null));
        var wrongSign = await staff.PostJsonAsync(StockUrl(product.Id), new StockMovementRequest(-1, StockReason.Received, null));
        var zero = await staff.PostJsonAsync(StockUrl(product.Id), new StockMovementRequest(0, StockReason.Received, null));
        var unknown = await staff.PostJsonAsync(StockUrl(Guid.NewGuid()), new StockMovementRequest(1, StockReason.Received, null));

        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, wrongSign.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, zero.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Stock));
    }

    [Fact]
    public async Task A_sale_does_not_add_stock_entries()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var before = await CountAsync(AuditAreas.Stock);

        var (_, _, _, sale) = await SellAsync(staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        (await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Mistake"))).EnsureSuccessStatusCode();

        Assert.Equal(before, await CountAsync(AuditAreas.Stock));
    }

    // ---- inquiry status ----

    [Theory]
    [InlineData(Roles.Staff)]
    [InlineData(Roles.Owner)]
    public async Task Changing_one_inquiry_status_writes_one_entry(string role)
    {
        var client = await factory.ClientAsync(role);
        var me = await MeAsync(client);
        var inquiryId = await InquiryAsync("Maria Santos");

        var response = await client.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Contacted));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(inquiryId));
        Assert.Equal((AuditAreas.Inquiries, "inquiry.status_changed"), (entry.Area, entry.Action));
        Assert.Equal("Marked Maria Santos's inquiry as Contacted", entry.Summary);
        Assert.Equal(("Inquiry", inquiryId.ToString(), "Maria Santos"), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Equal([new AuditChange("Status", "New", "Contacted")], entry.Changes);
        AssertActor(entry, me);
    }

    [Fact]
    public async Task Setting_the_status_it_already_has_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await InquiryAsync("Maria Santos", InquiryStatus.Contacted);

        var response = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Contacted));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await EntriesForAsync(inquiryId));
    }

    [Fact]
    public async Task Closing_an_inquiry_with_a_follow_up_writes_only_the_status_entry()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await InquiryAsync("Maria Santos");
        (await staff.PutJsonAsync(FollowUpUrl(inquiryId), new { followUpOn = Today.AddDays(3).ToString("yyyy-MM-dd") })).EnsureSuccessStatusCode();

        (await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Closed))).EnsureSuccessStatusCode();

        var entries = await EntriesForAsync(inquiryId);
        Assert.Equal(["inquiry.followup_set", "inquiry.status_changed"], entries.Select(e => e.Action).ToArray());
        Assert.Equal("Marked Maria Santos's inquiry as Closed", entries[1].Summary);
    }

    [Fact]
    public async Task A_refused_status_change_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, _, _, _) = await SellAsync(staff);
        var before = await CountAsync(AuditAreas.Inquiries);

        var sold = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.New));
        var invalid = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest((InquiryStatus)99));
        var unknown = await staff.PutJsonAsync(StatusUrl(Guid.NewGuid()), new UpdateInquiryStatusRequest(InquiryStatus.Contacted));

        Assert.Equal(HttpStatusCode.Conflict, sold.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Inquiries));
    }

    // ---- bulk status ----

    [Fact]
    public async Task A_bulk_status_change_writes_one_entry_naming_the_customers()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var me = await MeAsync(staff);
        var now = DateTimeOffset.UtcNow;
        var first = await InquiryAsync("Bulk Ana", createdAt: now.AddMinutes(-3));
        var second = await InquiryAsync("Bulk Ben", createdAt: now.AddMinutes(-2));
        var third = await InquiryAsync("Bulk Cara", createdAt: now.AddMinutes(-1));
        var before = await CountAsync(AuditAreas.Inquiries);

        var response = await staff.PutJsonAsync(BulkStatusUrl, new UpdateInquiriesStatusRequest([third, first, second], InquiryStatus.Contacted));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before + 1, await CountAsync(AuditAreas.Inquiries));
        var entry = await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking()
            .Where(a => a.Action == "inquiry.status_changed" && a.Summary.Contains("Bulk Ana")).SingleAsync());
        Assert.Equal(AuditAreas.Inquiries, entry.Area);
        Assert.Equal("Marked 3 inquiries as Contacted: Bulk Ana, Bulk Ben, Bulk Cara", entry.Summary);
        AssertActor(entry, me);
        Assert.Empty(await EntriesForAsync(first));
    }

    [Fact]
    public async Task A_bulk_status_change_lists_ten_names_then_how_many_more()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var now = DateTimeOffset.UtcNow;
        var ids = new List<Guid>();
        for (var i = 1; i <= 13; i++) ids.Add(await InquiryAsync($"Many {i:00}", createdAt: now.AddMinutes(i - 20)));

        (await staff.PutJsonAsync(BulkStatusUrl, new UpdateInquiriesStatusRequest(ids, InquiryStatus.Closed))).EnsureSuccessStatusCode();

        var entry = await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().SingleAsync(a => a.Summary.Contains("Many 01")));
        var names = string.Join(", ", Enumerable.Range(1, 10).Select(i => $"Many {i:00}"));
        Assert.Equal($"Marked 13 inquiries as Closed: {names} and 3 more", entry.Summary);
    }

    [Fact]
    public async Task A_bulk_status_change_skips_inquiries_that_already_have_the_status()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var now = DateTimeOffset.UtcNow;
        var same = await InquiryAsync("Skip Same", InquiryStatus.Contacted, now.AddMinutes(-2));
        var changes = await InquiryAsync("Skip Changes", createdAt: now.AddMinutes(-1));

        (await staff.PutJsonAsync(BulkStatusUrl, new UpdateInquiriesStatusRequest([same, changes], InquiryStatus.Contacted))).EnsureSuccessStatusCode();

        var entry = await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().SingleAsync(a => a.Summary.Contains("Skip Changes")));
        Assert.Equal("Marked 1 inquiry as Contacted: Skip Changes", entry.Summary);
        Assert.DoesNotContain("Skip Same", entry.Summary);
    }

    [Fact]
    public async Task A_bulk_status_change_where_nothing_changes_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var a = await InquiryAsync("Nothing A", InquiryStatus.Closed);
        var b = await InquiryAsync("Nothing B", InquiryStatus.Closed);
        var before = await CountAsync(AuditAreas.Inquiries);

        var response = await staff.PutJsonAsync(BulkStatusUrl, new UpdateInquiriesStatusRequest([a, b], InquiryStatus.Closed));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Inquiries));
    }

    [Fact]
    public async Task A_refused_bulk_status_change_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (soldId, _, _, _) = await SellAsync(staff);
        var other = await InquiryAsync("Refused Other");
        var before = await CountAsync(AuditAreas.Inquiries);

        var sold = await staff.PutJsonAsync(BulkStatusUrl, new UpdateInquiriesStatusRequest([soldId, other], InquiryStatus.Contacted));
        var none = await staff.PutJsonAsync(BulkStatusUrl, new UpdateInquiriesStatusRequest([], InquiryStatus.Closed));
        var invalid = await staff.PutJsonAsync(BulkStatusUrl, new UpdateInquiriesStatusRequest([other], (InquiryStatus)99));

        Assert.Equal(HttpStatusCode.Conflict, sold.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Inquiries));
    }

    // ---- follow-up ----

    [Theory]
    [InlineData(Roles.Staff)]
    [InlineData(Roles.Owner)]
    public async Task Setting_a_follow_up_writes_one_entry(string role)
    {
        var client = await factory.ClientAsync(role);
        var me = await MeAsync(client);
        var inquiryId = await InquiryAsync("Maria Santos");
        var date = Today.AddDays(5);

        var response = await client.PutJsonAsync(FollowUpUrl(inquiryId), new { followUpOn = date.ToString("yyyy-MM-dd") });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(inquiryId));
        Assert.Equal((AuditAreas.Inquiries, "inquiry.followup_set"), (entry.Area, entry.Action));
        Assert.Equal($"Set a follow-up for Maria Santos on {date.ToString("ddd, MMM d", CultureInfo.InvariantCulture)}", entry.Summary);
        Assert.Equal(("Inquiry", inquiryId.ToString(), "Maria Santos"), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Equal([new AuditChange("Follow-up date", null, date.ToString("yyyy-MM-dd"))], entry.Changes);
        AssertActor(entry, me);
    }

    [Fact]
    public async Task Moving_a_follow_up_shows_the_old_and_new_dates_and_the_same_date_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await InquiryAsync("Maria Santos");
        var first = Today.AddDays(2);
        var second = Today.AddDays(9);
        (await staff.PutJsonAsync(FollowUpUrl(inquiryId), new { followUpOn = first.ToString("yyyy-MM-dd") })).EnsureSuccessStatusCode();

        (await staff.PutJsonAsync(FollowUpUrl(inquiryId), new { followUpOn = first.ToString("yyyy-MM-dd") })).EnsureSuccessStatusCode();
        (await staff.PutJsonAsync(FollowUpUrl(inquiryId), new { followUpOn = second.ToString("yyyy-MM-dd") })).EnsureSuccessStatusCode();

        var entries = await EntriesForAsync(inquiryId);
        Assert.Equal(2, entries.Count);
        Assert.Equal([new AuditChange("Follow-up date", first.ToString("yyyy-MM-dd"), second.ToString("yyyy-MM-dd"))], entries[1].Changes);
    }

    [Fact]
    public async Task Clearing_a_follow_up_writes_an_entry_only_when_a_date_existed()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var me = await MeAsync(staff);
        var inquiryId = await InquiryAsync("Maria Santos");
        var date = Today.AddDays(4).ToString("yyyy-MM-dd");

        (await staff.PutJsonAsync(FollowUpUrl(inquiryId), new { followUpOn = (string?)null })).EnsureSuccessStatusCode();
        Assert.Empty(await EntriesForAsync(inquiryId));

        (await staff.PutJsonAsync(FollowUpUrl(inquiryId), new { followUpOn = date })).EnsureSuccessStatusCode();
        (await staff.PutJsonAsync(FollowUpUrl(inquiryId), new { followUpOn = (string?)null })).EnsureSuccessStatusCode();
        (await staff.PutJsonAsync(FollowUpUrl(inquiryId), new { followUpOn = (string?)null })).EnsureSuccessStatusCode();

        var entries = await EntriesForAsync(inquiryId);
        Assert.Equal(["inquiry.followup_set", "inquiry.followup_cleared"], entries.Select(e => e.Action).ToArray());
        var cleared = entries[1];
        Assert.Equal("Cleared the follow-up for Maria Santos", cleared.Summary);
        Assert.Equal(("Inquiry", inquiryId.ToString(), "Maria Santos"), (cleared.TargetType, cleared.TargetId, cleared.TargetLabel));
        Assert.Equal([new AuditChange("Follow-up date", date, null)], cleared.Changes);
        AssertActor(cleared, me);
    }

    [Fact]
    public async Task A_refused_follow_up_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var closed = await InquiryAsync("Closed One", InquiryStatus.Closed);
        var open = await InquiryAsync("Open One");
        var before = await CountAsync(AuditAreas.Inquiries);

        var onClosed = await staff.PutJsonAsync(FollowUpUrl(closed), new { followUpOn = Today.AddDays(2).ToString("yyyy-MM-dd") });
        var badDate = await staff.PutJsonAsync(FollowUpUrl(open), new { followUpOn = "soon" });
        var past = await staff.PutJsonAsync(FollowUpUrl(open), new { followUpOn = Today.AddDays(-1).ToString("yyyy-MM-dd") });
        var unknown = await staff.PutJsonAsync(FollowUpUrl(Guid.NewGuid()), new { followUpOn = Today.AddDays(2).ToString("yyyy-MM-dd") });

        Assert.Equal(HttpStatusCode.Conflict, onClosed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badDate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Inquiries));
    }

    // ---- notes ----

    [Theory]
    [InlineData(Roles.Staff)]
    [InlineData(Roles.Owner)]
    public async Task Adding_a_note_writes_one_entry_and_never_copies_the_text(string role)
    {
        var client = await factory.ClientAsync(role);
        var me = await MeAsync(client);
        var inquiryId = await InquiryAsync("Maria Santos");
        var text = $"Secret quote {Guid.NewGuid():N} 450 per box";

        var response = await client.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest(text));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(inquiryId));
        Assert.Equal((AuditAreas.Inquiries, "inquiry.note_added"), (entry.Area, entry.Action));
        Assert.Equal("Added a note to Maria Santos's inquiry", entry.Summary);
        Assert.Equal(("Inquiry", inquiryId.ToString(), "Maria Santos"), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Empty(entry.Changes);
        AssertActor(entry, me);

        var everything = await factory.WithDbAsync(db => db.Database
            .SqlQuery<string>($"""SELECT row_to_json(a)::text AS "Value" FROM "AuditEntries" a""").ToListAsync());
        Assert.DoesNotContain(everything, row => row.Contains(text) || row.Contains("Secret quote"));
    }

    [Fact]
    public async Task A_note_on_a_closed_inquiry_is_recorded()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await InquiryAsync("Maria Santos", InquiryStatus.Closed);

        (await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest("Bought elsewhere."))).EnsureSuccessStatusCode();

        Assert.Equal("inquiry.note_added", Assert.Single(await EntriesForAsync(inquiryId)).Action);
    }

    [Fact]
    public async Task A_refused_note_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await InquiryAsync("Maria Santos");
        var before = await CountAsync(AuditAreas.Inquiries);

        var unknown = await staff.PostJsonAsync(NoteUrl(Guid.NewGuid()), new AddInquiryNoteRequest("hello"));
        var blank = await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest("  "));
        var tooLong = await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest(new string('a', 1001)));

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Inquiries));
    }
}
