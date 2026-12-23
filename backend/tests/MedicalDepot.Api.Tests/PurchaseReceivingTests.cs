using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Application.Purchasing;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Purchasing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>Receiving a purchase order into stock. The class shares one database, so every test uses its own supplier and products.</summary>
public class PurchaseReceivingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/purchase-orders";
    private static string ReceiptsUrl(Guid id) => $"{Url}/{id}/receipts";
    private static DateOnly Today => BatchSupport.Today;

    private static ReceiptLineRequest Take(PurchaseOrderLineDto line, int quantity, string? lot = null, DateOnly? expiry = null) =>
        new(line.Id, quantity, lot, expiry);

    private static Task<HttpResponseMessage> PostReceiptAsync(HttpClient client, Guid orderId, params ReceiptLineRequest[] lines) =>
        client.PostJsonAsync(ReceiptsUrl(orderId), new ReceivePurchaseOrderRequest([.. lines]));

    private static async Task<PurchaseOrderDto> ReceiveAsync(HttpClient client, Guid orderId, params ReceiptLineRequest[] lines)
    {
        var response = await PostReceiptAsync(client, orderId, lines);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsAsync<PurchaseOrderDto>();
    }

    private static async Task<SupplierDto> SupplierAsync(HttpClient client)
    {
        var response = await client.PostJsonAsync("/api/admin/suppliers",
            new SupplierRequest("Supplier " + Guid.NewGuid().ToString("N")[..10], null, null, null, null));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsAsync<SupplierDto>();
    }

    private static async Task<PurchaseOrderDto> DraftAsync(HttpClient client, params PurchaseOrderLineRequest[] lines)
    {
        var response = await client.PostJsonAsync(Url, new PurchaseOrderRequest((await SupplierAsync(client)).Id, null, null, [.. lines]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<PurchaseOrderDto>();
    }

    private static async Task<PurchaseOrderDto> ActAsync(HttpClient client, Guid id, string action)
    {
        var response = await client.PostAsync($"{Url}/{id}/{action}", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsAsync<PurchaseOrderDto>();
    }

    private static async Task<PurchaseOrderDto> OrderedAsync(HttpClient client, params PurchaseOrderLineRequest[] lines) =>
        await ActAsync(client, (await DraftAsync(client, lines)).Id, "order");

    private static async Task<PurchaseOrderDto> GetAsync(HttpClient client, Guid id) =>
        await (await client.GetAsync($"{Url}/{id}")).ReadAsAsync<PurchaseOrderDto>();

    private static Task<AdminProductDto> UntrackedAsync(HttpClient staff) => BatchSupport.TrackedProductAsync(staff, tracks: false);

    private static async Task<AdminProductDto> ProductAsync(HttpClient staff, Guid id) =>
        await (await staff.GetAsync($"/api/admin/products/{id}")).ReadAsAsync<AdminProductDto>();

    private Task<List<AuditEntry>> EntriesForAsync(Guid id)
    {
        var targetId = id.ToString();
        return factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().Where(a => a.TargetId == targetId).OrderBy(a => a.At).ToListAsync());
    }

    private static async Task AssertErrorsAsync(HttpResponseMessage response, params (string Field, string Message)[] expected)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadAsAsync<ValidationProblemDetails>();
        Assert.Equal(expected.Order(), problem.Errors.SelectMany(e => e.Value.Select(m => (e.Key, m))).Order());
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response, string message)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(message, (await response.ReadAsAsync<ProblemDetails>()).Title);
    }

    /// <summary>The order, its stock and its products are as they were before anything was received.</summary>
    private async Task AssertNothingReceivedAsync(HttpClient staff, PurchaseOrderDto order)
    {
        var now = await GetAsync(staff, order.Id);
        Assert.Equal(PurchaseOrderStatus.Ordered, now.Status);
        Assert.All(now.Lines, l => Assert.Equal(0, l.ReceivedQuantity));
        Assert.Empty(now.Receipts);
        Assert.DoesNotContain(await EntriesForAsync(order.Id), e => e.Action == "purchase_order.received");
        foreach (var line in order.Lines)
        {
            Assert.DoesNotContain(await EntriesForAsync(line.ProductId), e => e.Action == "stock.moved");
            Assert.Equal(3.25m, (await ProductAsync(staff, line.ProductId)).CostPrice);
        }
        var ids = order.Lines.Select(l => l.ProductId).ToList();
        Assert.False(await factory.WithDbAsync(db => db.StockMovements.AnyAsync(m => ids.Contains(m.ProductId))));
        Assert.False(await factory.WithDbAsync(db => db.StockBatches.AnyAsync(b => ids.Contains(b.ProductId))));
    }

    [Fact]
    public async Task An_order_is_received_in_part_and_then_in_full()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var first = await UntrackedAsync(staff);
        var second = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new(first.Id, 10, 3.25m), new(second.Id, 4, 3.25m));

        var partly = await ReceiveAsync(staff, order.Id, Take(order.Lines[0], 6));

        Assert.Equal(PurchaseOrderStatus.PartlyReceived, partly.Status);
        Assert.Equal([6, 0], partly.Lines.Select(l => l.ReceivedQuantity));
        Assert.Equal((6, 0), (await SalesSupport.OnHandAsync(staff, first.Id), await SalesSupport.OnHandAsync(staff, second.Id)));

        // The rest, with the lines the other way round.
        var full = await ReceiveAsync(staff, order.Id, Take(order.Lines[1], 4), Take(order.Lines[0], 4));

        Assert.Equal((PurchaseOrderStatus.Received, false), (full.Status, full.ClosedShort));
        Assert.Equal([10, 4], full.Lines.Select(l => l.ReceivedQuantity));
        Assert.Equal((10, 4), (await SalesSupport.OnHandAsync(staff, first.Id), await SalesSupport.OnHandAsync(staff, second.Id)));

        await AssertConflictAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 1)),
            "Only an ordered or partly received order can be received. This order is received.");
    }

    [Fact]
    public async Task Receipts_are_ordinary_received_movements_and_the_orders_history()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var tracked = await BatchSupport.TrackedProductAsync(staff);
        var plain = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new(tracked.Id, 10, 3.25m), new(plain.Id, 4, 3.25m));
        await ReceiveAsync(staff, order.Id, Take(order.Lines[1], 1));
        // A movement of the same product that did not come from the order stays out of its history.
        await TestData.AddStockAsync(factory, plain.Id, 50);

        var after = await ReceiveAsync(staff, order.Id, Take(order.Lines[1], 3), Take(order.Lines[0], 2, " A1 ", Today.AddDays(60)));

        // Newest first; the lines of one receipt follow the order's lines.
        Assert.Equal(
            [(tracked.Name, 2, "A1", "Test Staff"), (plain.Name, 3, null, "Test Staff"), (plain.Name, 1, null, "Test Staff")],
            after.Receipts.Select(r => (r.ProductName, r.Quantity, r.LotNumber, r.CreatedBy)));
        Assert.Equal(after.Receipts, (await GetAsync(staff, order.Id)).Receipts);

        var movement = (await (await staff.GetAsync(BatchSupport.StockUrl(tracked.Id))).ReadAsAsync<List<StockMovementDto>>()).Single();
        Assert.Equal((after.Receipts[0].Id, 2, StockReason.Received, order.Number, "A1"),
            (movement.Id, movement.QuantityChange, movement.Reason, movement.Note, movement.LotNumber));
        Assert.Equal(order.Lines[0].Id, await factory.WithDbAsync(db =>
            db.StockMovements.Where(m => m.Id == movement.Id).Select(m => m.PurchaseOrderLineId).SingleAsync()));

        // Editing and closing answer with the history, too.
        var edited = await (await staff.PutJsonAsync($"{Url}/{order.Id}", new PurchaseOrderRequest(order.SupplierId, null, "Late", null)))
            .ReadAsAsync<PurchaseOrderDto>();
        Assert.Equal(after.Receipts, edited.Receipts);
        Assert.Equal(after.Receipts, (await ActAsync(staff, order.Id, "close")).Receipts);
    }

    [Fact]
    public async Task More_than_is_outstanding_or_less_than_one_is_refused()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await UntrackedAsync(staff);
        var other = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new(product.Id, 10, 3.25m), new(other.Id, 1, 3.25m));
        const string tooFew = "Quantity must be 1 or more.";

        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 11)), ("lines[0].quantity", "At most 10 still to receive."));
        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 0)), ("lines[0].quantity", tooFew));
        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], -1)), ("lines[0].quantity", tooFew));
        await AssertNothingReceivedAsync(staff, order);

        await ReceiveAsync(staff, order.Id, Take(order.Lines[0], 7));
        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 4)), ("lines[0].quantity", "At most 3 still to receive."));
        await ReceiveAsync(staff, order.Id, Take(order.Lines[0], 3));
        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 1)), ("lines[0].quantity", "At most 0 still to receive."));
        Assert.Equal(10, await SalesSupport.OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task A_receipt_needs_lines_of_this_order_each_listed_once()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new PurchaseOrderLineRequest(product.Id, 10, 3.25m));
        var other = await OrderedAsync(staff, new PurchaseOrderLineRequest(product.Id, 10, 3.25m));
        const string none = "Enter a quantity for at least one line.";
        const string foreign = "This line is not on the order.";

        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id), ("lines", none));
        await AssertErrorsAsync(await staff.PostJsonAsync(ReceiptsUrl(order.Id), new ReceivePurchaseOrderRequest(null)), ("lines", none));
        await AssertErrorsAsync(
            await PostReceiptAsync(staff, order.Id, null!, Take(other.Lines[0], 1), Take(order.Lines[0], 1), Take(order.Lines[0], 1)),
            ("lines[0].lineId", foreign), ("lines[1].lineId", foreign), ("lines[3].lineId", "This line is listed twice."));
        await AssertNothingReceivedAsync(staff, order);
    }

    [Fact]
    public async Task A_tracked_product_is_received_into_a_new_and_an_existing_lot()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        var order = await OrderedAsync(staff, new PurchaseOrderLineRequest(product.Id, 10, 3.25m));
        var line = order.Lines[0];

        await ReceiveAsync(staff, order.Id, Take(line, 4, "A1", Today.AddDays(60)));
        await ReceiveAsync(staff, order.Id, Take(line, 1, " a1 ", Today.AddDays(60)));
        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(line, 1, "A1", Today.AddDays(90))),
            ("lines[0].expiryDate", $"Lot A1 already expires on {Today.AddDays(60):yyyy-MM-dd}."));
        await ReceiveAsync(staff, order.Id, Take(line, 5, "B2", Today.AddDays(90)));

        Assert.Equal(new Dictionary<string, int> { ["A1"] = 5, ["B2"] = 5 }, await BatchSupport.BalancesAsync(factory, product.Id));
        Assert.Equal(10, await SalesSupport.OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task Lot_and_expiry_follow_the_rules_of_a_received_movement()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var tracked = await BatchSupport.TrackedProductAsync(staff);
        var plain = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new(tracked.Id, 10, 3.25m), new(plain.Id, 10, 3.25m));
        var (trackedLine, plainLine) = (order.Lines[0], order.Lines[1]);
        const string untracked = "This product does not track expiry.";

        // Every bad line is reported at once.
        await AssertErrorsAsync(
            await PostReceiptAsync(staff, order.Id, Take(plainLine, 1, "A1"), Take(trackedLine, 1)),
            ("lines[0].lotNumber", untracked), ("lines[1].lotNumber", "Lot number is required."), ("lines[1].expiryDate", "Expiry date is required."));
        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(plainLine, 1, null, Today.AddDays(9))), ("lines[0].expiryDate", untracked));
        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(trackedLine, 1, new string('x', 51), Today.AddDays(-1))),
            ("lines[0].lotNumber", "Lot number must be 50 characters or fewer."), ("lines[0].expiryDate", "Expiry date must be today or later."));
        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(trackedLine, 1, "A1", Today.AddYears(21))),
            ("lines[0].expiryDate", "Expiry date must be within 20 years."));
        await AssertNothingReceivedAsync(staff, order);
    }

    [Fact]
    public async Task Whether_a_product_tracks_expiry_is_decided_when_receiving()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new PurchaseOrderLineRequest(product.Id, 10, 3.25m));
        await factory.WithDbAsync(db => db.Products.Where(p => p.Id == product.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.TracksExpiry, true)));

        await AssertErrorsAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 1, null, Today.AddDays(30))),
            ("lines[0].lotNumber", "Lot number is required."));
        await ReceiveAsync(staff, order.Id, Take(order.Lines[0], 1, "A1", Today.AddDays(30)));
    }

    [Fact]
    public async Task One_bad_line_receives_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var first = await BatchSupport.TrackedProductAsync(staff);
        var second = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new(first.Id, 10, 5m), new(second.Id, 4, 6m));

        await AssertErrorsAsync(
            await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 10, "A1", Today.AddDays(60)), Take(order.Lines[1], 5)),
            ("lines[1].quantity", "At most 4 still to receive."));

        await AssertNothingReceivedAsync(staff, order);
    }

    [Fact]
    public async Task The_cost_price_becomes_the_unit_cost_unless_it_is_zero_or_the_same()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var changed = await UntrackedAsync(staff);
        var free = await UntrackedAsync(staff);
        var same = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new(changed.Id, 10, 4.10m), new(free.Id, 10, 0m), new(same.Id, 10, 3.25m));

        await ReceiveAsync(staff, order.Id, [.. order.Lines.Select(l => Take(l, 1))]);

        var after = await ProductAsync(staff, changed.Id);
        Assert.Equal(4.10m, after.CostPrice);
        Assert.True(after.UpdatedAt > changed.UpdatedAt);
        foreach (var product in new[] { free, same })
        {
            var untouched = await ProductAsync(staff, product.Id);
            Assert.Equal((3.25m, product.UpdatedAt), (untouched.CostPrice, untouched.UpdatedAt));
        }
    }

    [Fact]
    public async Task Two_receipts_of_the_full_quantity_at_once_receive_it_once()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        for (var i = 0; i < 5; i++)
        {
            var product = await UntrackedAsync(staff);
            var order = await OrderedAsync(staff, new PurchaseOrderLineRequest(product.Id, 10, 4m));

            var responses = await Task.WhenAll(
                PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 10)), PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 10)));

            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
            Assert.Equal(10, await SalesSupport.OnHandAsync(staff, product.Id));
            Assert.Single((await GetAsync(staff, order.Id)).Receipts);
        }
    }

    [Fact]
    public async Task Orders_for_the_same_products_in_opposite_line_order_can_be_received_at_once()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var a = await UntrackedAsync(staff);
        var b = await UntrackedAsync(staff);
        for (var i = 0; i < 5; i++)
        {
            var one = await OrderedAsync(staff, new(a.Id, 1, 4m + i), new(b.Id, 1, 4m + i));
            var two = await OrderedAsync(staff, new(b.Id, 1, 5m + i), new(a.Id, 1, 5m + i));

            var responses = await Task.WhenAll(new[] { one, two }.Select(o => PostReceiptAsync(staff, o.Id, [.. o.Lines.Select(l => Take(l, 1))])));

            Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        }
        Assert.Equal((10, 10), (await SalesSupport.OnHandAsync(staff, a.Id), await SalesSupport.OnHandAsync(staff, b.Id)));
    }

    [Fact]
    public async Task On_order_counts_what_placed_orders_still_owe()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await UntrackedAsync(staff);
        async Task<int> OnOrderAsync() => (await ProductAsync(staff, product.Id)).OnOrder;
        Assert.Equal(0, product.OnOrder);

        var order = await DraftAsync(staff, new PurchaseOrderLineRequest(product.Id, 10, 3.25m));
        Assert.Equal(0, await OnOrderAsync());
        await ActAsync(staff, order.Id, "order");
        Assert.Equal(10, await OnOrderAsync());
        var second = await OrderedAsync(staff, new PurchaseOrderLineRequest(product.Id, 5, 3.25m));
        Assert.Equal(15, await OnOrderAsync());
        await ActAsync(staff, second.Id, "cancel");
        await ReceiveAsync(staff, order.Id, Take(order.Lines[0], 4));
        Assert.Equal(6, await OnOrderAsync());

        var closed = await ActAsync(staff, order.Id, "close");

        Assert.Equal((PurchaseOrderStatus.Received, true, 4), (closed.Status, closed.ClosedShort, closed.Lines[0].ReceivedQuantity));
        Assert.Equal(0, await OnOrderAsync());
        await AssertConflictAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 1)),
            "Only an ordered or partly received order can be received. This order is received.");
    }

    [Fact]
    public async Task A_draft_a_cancelled_and_an_unknown_order_cannot_be_received()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await UntrackedAsync(staff);
        var order = await DraftAsync(staff, new PurchaseOrderLineRequest(product.Id, 10, 3.25m));
        const string rule = "Only an ordered or partly received order can be received. This order is ";

        await AssertConflictAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 1)), rule + "a draft.");
        await ActAsync(staff, order.Id, "cancel");
        await AssertConflictAsync(await PostReceiptAsync(staff, order.Id, Take(order.Lines[0], 1)), rule + "cancelled.");
        Assert.Equal(HttpStatusCode.NotFound, (await PostReceiptAsync(staff, Guid.NewGuid(), Take(order.Lines[0], 1))).StatusCode);
        Assert.Equal(0, await SalesSupport.OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task An_order_placed_with_a_supplier_since_made_inactive_can_be_received()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new PurchaseOrderLineRequest(product.Id, 10, 3.25m));
        (await staff.PutJsonAsync($"/api/admin/suppliers/{order.SupplierId}", new SupplierRequest(order.SupplierName, null, null, null, null, false)))
            .EnsureSuccessStatusCode();

        Assert.Equal(PurchaseOrderStatus.Received, (await ReceiveAsync(staff, order.Id, Take(order.Lines[0], 10))).Status);
    }

    [Fact]
    public async Task A_receipt_is_audited_line_by_line_with_the_cost_changes_and_the_stock_movements()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var tracked = await BatchSupport.TrackedProductAsync(staff);
        var plain = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new(tracked.Id, 10, 4.10m), new(plain.Id, 4, 3.25m));
        await ReceiveAsync(staff, order.Id, Take(order.Lines[0], 4, "A1", Today.AddDays(60)));
        await ReceiveAsync(staff, order.Id, Take(order.Lines[0], 6, "B2", Today.AddDays(90)), Take(order.Lines[1], 4));

        var received = (await EntriesForAsync(order.Id)).Where(e => e.Action == "purchase_order.received").ToList();

        Assert.Equal([$"Received 4 units of purchase order {order.Number}", $"Received 10 units of purchase order {order.Number}"],
            received.Select(e => e.Summary));
        Assert.All(received, e =>
        {
            Assert.Equal((AuditAreas.Purchasing, "PurchaseOrder", order.Number, "Test Staff"), (e.Area, e.TargetType, e.TargetLabel, e.ActorName));
            Assert.NotNull(e.ActorId);
        });
        var (trackedLabel, plainLabel) = ($"{tracked.Name} ({tracked.Sku})", $"{plain.Name} ({plain.Sku})");
        Assert.Equal(
            [
                new AuditChange("Status", "Ordered", "PartlyReceived"),
                new AuditChange($"Received: {trackedLabel}", "0 of 10", "4 of 10 (lot A1)"),
                new AuditChange($"Cost price: {trackedLabel}", "₱3.25", "₱4.10"),
            ],
            received[0].Changes);
        Assert.Equal(
            [
                new AuditChange("Status", "PartlyReceived", "Received"),
                new AuditChange($"Received: {trackedLabel}", "4 of 10", "10 of 10 (lot B2)"),
                new AuditChange($"Received: {plainLabel}", "0 of 4", "4 of 4"),
            ],
            received[1].Changes);

        var moved = (await EntriesForAsync(tracked.Id)).Where(e => e.Action == "stock.moved").ToList();
        Assert.Equal([$"Received: +4 × {tracked.Name} (lot A1)", $"Received: +6 × {tracked.Name} (lot B2)"], moved.Select(e => e.Summary));
        Assert.Equal([new AuditChange("Stock on hand", "4", "10")], moved[1].Changes);
        Assert.All(moved, e => Assert.Equal((AuditAreas.Stock, "Test Staff"), (e.Area, e.ActorName)));
    }

    [Fact]
    public async Task Only_callers_with_purchasing_can_receive()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await UntrackedAsync(staff);
        var order = await OrderedAsync(staff, new PurchaseOrderLineRequest(product.Id, 10, 3.25m));
        async Task<HttpStatusCode> StatusAsync(HttpClient client) =>
            (await PostReceiptAsync(client, order.Id, Take(order.Lines[0], 1))).StatusCode;

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(factory.CreateClient()));
        var without = await factory.CreateCustomRoleAsync(null, Permissions.Products, Permissions.Inquiries);
        foreach (var role in new[] { Roles.Investor, without })
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(await factory.ClientAsync(role)));
        // Purchasing alone is enough, although receiving writes stock.
        var with = await factory.CreateCustomRoleAsync(null, Permissions.Purchasing);
        foreach (var role in new[] { Roles.Staff, Roles.Owner, with })
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(await factory.ClientAsync(role)));
        Assert.Equal(3, await SalesSupport.OnHandAsync(staff, product.Id));
    }
}
