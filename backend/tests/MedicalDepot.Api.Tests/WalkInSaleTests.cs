using System.Net;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Api.Tests;

internal static class WalkInSupport
{
    public const string Url = "/api/admin/sales";

    /// <summary>A product with a unique name and SKU and some stock.</summary>
    public static async Task<AdminProductDto> ProductAsync(
        ApiFactory factory, HttpClient staff, int stock, decimal price = 5.50m, bool published = true, string? name = null)
    {
        var category = await TestData.CreateCategoryAsync(staff);
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with
        {
            Name = name ?? $"Counter item {Guid.NewGuid():N}"[..40],
            Price = price,
            IsPublished = published,
        });
        if (stock > 0) await TestData.AddStockAsync(factory, product.Id, stock);
        return product;
    }

    public static WalkInSaleRequest Sale(string? source, string? customer, params (Guid ProductId, int Quantity, decimal Price)[] lines) =>
        new(Guid.NewGuid(), source, customer, lines.Select(l => (WalkInSaleLineRequest?)new WalkInSaleLineRequest(l.ProductId, l.Quantity, l.Price)).ToList(), PaymentMethod: "Cash");

    public static async Task<SaleDto> RecordAsync(HttpClient client, WalkInSaleRequest request)
    {
        var response = await client.PostJsonAsync(Url, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<SaleDto>();
    }

    public static async Task<string> ConflictTitleAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        return System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("title").GetString()!;
    }
}

/// <summary>Recording and voiding a sale that did not come from an inquiry.</summary>
public class WalkInSaleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = WalkInSupport.Url;

    private Task<List<AuditEntry>> EntriesAsync(Guid saleId) =>
        factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().Where(a => a.TargetId == saleId.ToString()).ToListAsync());

    private Task<List<StockMovement>> MovementsAsync(Guid productId, StockReason reason) =>
        factory.WithDbAsync(db => db.StockMovements.AsNoTracking().Where(m => m.ProductId == productId && m.Reason == reason).ToListAsync());

    [Fact]
    public async Task Recording_then_voiding_moves_the_stock_down_and_back_and_is_audited()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 10);
        var request = WalkInSupport.Sale("WalkIn", "  Ana Cruz ", (product.Id, 3, 6.25m));

        var response = await staff.PostJsonAsync(Url, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"{Url}/{request.Id}", response.Headers.Location?.ToString());
        Assert.DoesNotContain("cost", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        var sale = await response.ReadAsAsync<SaleDto>();
        Assert.Equal((request.Id, null, SaleSource.WalkIn, "Ana Cruz", SaleStatus.Completed, 18.75m),
            (sale.Id, sale.InquiryId, sale.Source, sale.CustomerName, sale.Status, sale.Total));
        Assert.Equal(new SaleLineDto(product.Id, product.Name, 3, 6.25m, 18.75m), Assert.Single(sale.Lines));
        Assert.Equal(7, await SalesSupport.OnHandAsync(staff, product.Id));
        var shortId = sale.Id.ToString("N")[..8];
        var sold = Assert.Single(await MovementsAsync(product.Id, StockReason.Sold));
        Assert.Equal((-3, $"Sale {shortId}"), (sold.QuantityChange, sold.Note));
        Assert.Equal(3.25m, await factory.WithDbAsync(db => db.SaleLines.Where(l => l.SaleId == sale.Id).Select(l => l.UnitCost).SingleAsync()));

        var voided = await owner.PostJsonAsync($"{Url}/{sale.Id}/void", new VoidSaleRequest("Wrong item"));

        Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
        var after = await voided.ReadAsAsync<SaleDto>();
        Assert.Equal((SaleStatus.Voided, "Ana Cruz", SaleSource.WalkIn), (after.Status, after.CustomerName, after.Source));
        Assert.Equal(10, await SalesSupport.OnHandAsync(staff, product.Id));
        var returned = Assert.Single(await MovementsAsync(product.Id, StockReason.Returned));
        Assert.Equal((3, $"Void of sale {shortId}"), (returned.QuantityChange, returned.Note));

        var entries = await EntriesAsync(sale.Id);
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, e => (e.Area, e.Action, e.Summary, e.TargetLabel) ==
            (AuditAreas.Sales, "sale.recorded", "Recorded a walk-in sale of ₱18.75 to Ana Cruz", "Ana Cruz"));
        Assert.Contains(entries, e => (e.Action, e.Summary) == ("sale.voided", "Voided the sale to Ana Cruz: Wrong item"));
    }

    [Theory]
    [InlineData(null, SaleSource.WalkIn, "a walk-in sale")]
    [InlineData("Phone", SaleSource.Phone, "a phone sale")]
    [InlineData("Chat", SaleSource.Chat, "a chat sale")]
    [InlineData("Other", SaleSource.Other, "a sale")]
    public async Task The_source_is_stored_and_worded_in_the_audit_log(string? source, SaleSource expected, string phrase)
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await WalkInSupport.ProductAsync(factory, owner, stock: 5);

        var sale = await WalkInSupport.RecordAsync(owner, WalkInSupport.Sale(source, "  ", (product.Id, 1, 1_250m)));
        (await owner.PostJsonAsync($"{Url}/{sale.Id}/void", new VoidSaleRequest("Oops"))).EnsureSuccessStatusCode();

        Assert.Equal((expected, null), (sale.Source, sale.CustomerName));
        var entries = await EntriesAsync(sale.Id);
        Assert.Contains(entries, e => (e.Summary, e.TargetLabel) == ($"Recorded {phrase} of ₱1,250.00", null));
        Assert.Contains(entries, e => e.Summary == $"Voided {phrase} of ₱1,250.00: Oops");
    }

    [Fact]
    public async Task Sending_the_same_id_again_returns_the_recorded_sale_and_changes_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 2);
        var request = WalkInSupport.Sale("Phone", "Ben", (product.Id, 2, 5m));
        await WalkInSupport.RecordAsync(staff, request);

        // Same id, whatever the body says now (the second would not even be valid on its own).
        foreach (var again in new[] { request, request with { Source = "Nope", CustomerName = "Someone else", Lines = [] } })
        {
            var response = await staff.PostJsonAsync(Url, again);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var sale = await response.ReadAsAsync<SaleDto>();
            Assert.Equal((request.Id, "Ben", SaleSource.Phone, 10m), (sale.Id, sale.CustomerName, sale.Source, sale.Total));
        }
        Assert.Equal(0, await SalesSupport.OnHandAsync(staff, product.Id));
        Assert.Single(await EntriesAsync(request.Id));
    }

    [Fact]
    public async Task Without_the_sales_module_the_id_of_an_older_or_inquiry_sale_is_a_conflict_that_reveals_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 5);
        var older = WalkInSupport.Sale("WalkIn", "Secret Name", (product.Id, 1, 5m));
        await WalkInSupport.RecordAsync(staff, older);
        await factory.WithDbAsync(db => db.Sales.Where(s => s.Id == older.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SoldAt, DateTimeOffset.UtcNow.AddDays(-2))));
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 5));
        var sold = await staff.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 1, 5m)], PaymentMethod: "Cash"));
        var inquirySale = await sold.ReadAsAsync<SaleDto>();

        foreach (var id in new[] { older.Id, inquirySale.Id })
        {
            var response = await staff.PostJsonAsync(Url, older with { Id = id });

            Assert.Equal("This sale was already recorded and nothing was changed. Ask someone who can see all sales to check it.",
                await WalkInSupport.ConflictTitleAsync(response));
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("Secret Name", body);
            Assert.DoesNotContain("Maria Santos", body);
            Assert.DoesNotContain("total", body);

            var asOwner = await owner.PostJsonAsync(Url, older with { Id = id });
            Assert.Equal(HttpStatusCode.OK, asOwner.StatusCode);
            Assert.Equal(id, (await asOwner.ReadAsAsync<SaleDto>()).Id);
            Assert.Single(await EntriesAsync(id));
        }
        Assert.Equal(4, await SalesSupport.OnHandAsync(staff, product.Id));
    }

    [Theory]
    [InlineData("2026-03-10T15:50:00Z", "2026-03-10T16:20:00Z", true)] // 23:50, sent again 00:20 the next Philippine day
    [InlineData("2026-03-10T15:50:00Z", "2026-03-10T16:51:00Z", false)] // sent again after more than an hour, the next day
    [InlineData("2026-03-10T16:05:00Z", "2026-03-11T15:55:00Z", true)] // 00:05, sent again 23:55 the same day
    public async Task A_resend_works_the_same_day_or_within_an_hour(string soldAt, string resentAt, bool replayed)
    {
        var client = await factory.ClientAsync(Roles.Staff);
        var product = await WalkInSupport.ProductAsync(factory, client, stock: 5);
        var request = WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 5m));

        // The use case itself, because a signed-in request needs the real time for its token.
        async Task<Result<RecordedSale>> SendAsync(string at, string role)
        {
            using var scope = factory.Services.CreateScope();
            var clock = new MutableClock(DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture));
            var record = ActivatorUtilities.CreateInstance<RecordWalkInSale>(scope.ServiceProvider, clock);
            return await record.ExecuteAsync(request, new CurrentUser("u", "u", "U", [role]));
        }

        Assert.True((await SendAsync(soldAt, Roles.Staff)).Value.Created);
        var again = await SendAsync(resentAt, Roles.Staff);
        Assert.Equal(replayed ? ResultKind.Success : ResultKind.Conflict, again.Kind);
        if (replayed) Assert.False(again.Value.Created);
        Assert.False((await SendAsync(resentAt, Roles.Owner)).Value.Created);
        Assert.Equal(4, await SalesSupport.OnHandAsync(client, product.Id));
    }

    [Fact]
    public async Task The_same_sale_sent_many_times_at_once_is_recorded_once_even_when_it_takes_the_last_unit()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 1);
        var request = WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 5m));

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => staff.PostJsonAsync(Url, request)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(0, await SalesSupport.OnHandAsync(staff, product.Id));
        Assert.Single(await EntriesAsync(request.Id));
    }

    [Fact]
    public async Task One_id_raced_with_different_products_still_records_one_sale()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var id = Guid.NewGuid();
        var products = new List<AdminProductDto>();
        for (var i = 0; i < 6; i++) products.Add(await WalkInSupport.ProductAsync(factory, staff, stock: 5));

        var responses = await Task.WhenAll(products.Select(p =>
            staff.PostJsonAsync(Url, WalkInSupport.Sale("WalkIn", null, (p.Id, 1, 5m)) with { Id = id })));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var onHand = new List<int>();
        foreach (var product in products) onHand.Add(await SalesSupport.OnHandAsync(staff, product.Id));
        Assert.Equal(29, onHand.Sum()); // only the winner's unit left
        Assert.Single(await EntriesAsync(id));
    }

    [Fact]
    public async Task Two_different_sales_of_the_last_unit_leave_one_winner()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 1);

        var responses = await Task.WhenAll(
            staff.PostJsonAsync(Url, WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 5m))),
            staff.PostJsonAsync(Url, WalkInSupport.Sale("Chat", null, (product.Id, 1, 5m))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal($"Not enough stock for {product.Name}. On hand: 0.",
            await WalkInSupport.ConflictTitleAsync(Assert.Single(responses, r => r.StatusCode != HttpStatusCode.Created)));
        Assert.Equal(0, await SalesSupport.OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task A_shortage_on_one_line_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var enough = await WalkInSupport.ProductAsync(factory, staff, stock: 5);
        var tooFew = await WalkInSupport.ProductAsync(factory, staff, stock: 1);
        var request = WalkInSupport.Sale("WalkIn", null, (enough.Id, 1, 5m), (tooFew.Id, 2, 5m));

        var response = await staff.PostJsonAsync(Url, request);

        Assert.Equal($"Not enough stock for {tooFew.Name}. On hand: 1.", await WalkInSupport.ConflictTitleAsync(response));
        Assert.Equal(5, await SalesSupport.OnHandAsync(staff, enough.Id));
        Assert.False(await factory.WithDbAsync(db => db.Sales.AnyAsync(s => s.Id == request.Id)));
        Assert.Empty(await EntriesAsync(request.Id));
    }

    [Fact]
    public async Task A_tracked_product_sells_unexpired_batches_soonest_first_and_a_void_returns_them()
    {
        var today = BatchSupport.Today;
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 10, "OLD", today.AddDays(5));
        await BatchSupport.ReceiveAsync(staff, product.Id, 4, "LATE", today.AddDays(200));
        await BatchSupport.ReceiveAsync(staff, product.Id, 2, "SOON", today.AddDays(20));
        var old = (await BatchSupport.BatchesAsync(staff, product.Id)).Single(b => b.LotNumber == "OLD");
        await BatchSupport.SetExpiryAsync(staff, product.Id, old, today.AddDays(-1));

        var tooMany = await staff.PostJsonAsync(Url, WalkInSupport.Sale("WalkIn", null, (product.Id, 7, 5m)));
        Assert.Equal($"Not enough unexpired stock for {product.Name}. Available: 6.", await WalkInSupport.ConflictTitleAsync(tooMany));

        var sale = await WalkInSupport.RecordAsync(staff, WalkInSupport.Sale("WalkIn", null, (product.Id, 3, 5m)));
        var balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal((10, 3, 0), (balances["OLD"], balances["LATE"], balances["SOON"]));

        (await owner.PostJsonAsync($"{Url}/{sale.Id}/void", new VoidSaleRequest("Mistake"))).EnsureSuccessStatusCode();
        balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal((10, 4, 2), (balances["OLD"], balances["LATE"], balances["SOON"]));
    }

    [Fact]
    public async Task An_unpublished_product_can_be_sold_for_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 1, published: false);

        var sale = await WalkInSupport.RecordAsync(staff, WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 0m)));

        Assert.Equal(0m, sale.Total);
    }

    [Fact]
    public async Task Field_errors_are_keyed_and_nothing_is_recorded()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var a = await WalkInSupport.ProductAsync(factory, staff, stock: 5);
        var b = await WalkInSupport.ProductAsync(factory, staff, stock: 5);

        async Task<Dictionary<string, string[]>> ErrorsAsync(object request)
        {
            var response = await staff.PostJsonAsync(Url, request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return await SettingsApi.ErrorsAsync(response);
        }

        var valid = WalkInSupport.Sale("WalkIn", null, (a.Id, 1, 5m));
        Assert.Equal(["id", "source", "customerName", "lines"], (await ErrorsAsync(
            new WalkInSaleRequest(Guid.Empty, "Inquiry", new string('x', 121), [], PaymentMethod: "Cash"))).Keys);
        Assert.Equal(["source"], (await ErrorsAsync(valid with { Source = "2" })).Keys);
        Assert.Equal(["lines"], (await ErrorsAsync(valid with { Lines = null })).Keys);
        Assert.Equal(["lines"], (await ErrorsAsync(valid with { Lines = [null] })).Keys);
        Assert.Equal(["lines"], (await ErrorsAsync(valid with { Lines = Enumerable.Repeat(valid.Lines![0], 101).ToList() })).Keys);

        var errors = await ErrorsAsync(WalkInSupport.Sale("WalkIn", null,
            (a.Id, 0, 5m), (a.Id, 1, 5m), (Guid.NewGuid(), 1, 5m), (b.Id, 1000, 5.555m)));
        Assert.Equal(["lines[0].quantity", "lines[1].productId", "lines[2].productId", "lines[3].quantity", "lines[3].unitPrice"], errors.Keys);
        Assert.Equal(["Product not found."], errors["lines[2].productId"]);

        // A price that was left out is not a price of zero.
        Assert.Equal(["lines[0].unitPrice"], (await ErrorsAsync(
            new { id = Guid.NewGuid(), source = "WalkIn", paymentMethod = "Cash", lines = new[] { new { productId = a.Id, quantity = 1 } } })).Keys);
        Assert.Equal(["lines[0].unitPrice"], (await ErrorsAsync(WalkInSupport.Sale("WalkIn", null, (a.Id, 1, 10_000_000m)))).Keys);

        Assert.Equal(5, await SalesSupport.OnHandAsync(staff, a.Id));
        Assert.Equal(5, await SalesSupport.OnHandAsync(staff, b.Id));
    }

    [Fact]
    public async Task Record_sales_alone_is_enough_to_record_but_not_to_void_and_sales_alone_cannot_record()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 5);
        var recorder = await factory.ClientAsync(await factory.CreateCustomRoleAsync(null, "record_sales"));
        var manager = await factory.ClientAsync(await factory.CreateCustomRoleAsync(null, "sales"));

        var sale = await WalkInSupport.RecordAsync(recorder, WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 5m)));

        Assert.Equal(HttpStatusCode.Forbidden, (await recorder.PostJsonAsync($"{Url}/{sale.Id}/void", new VoidSaleRequest("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await recorder.GetAsync($"{Url}/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await manager.PostJsonAsync(Url, WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 5m)))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostJsonAsync($"{Url}/{sale.Id}/void", new VoidSaleRequest("x"))).StatusCode);
    }
}
