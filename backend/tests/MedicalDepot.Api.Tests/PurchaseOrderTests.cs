using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Purchasing;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Purchasing;
using MedicalDepot.Domain.Settings;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>The purchase orders API, receiving aside. The class shares one database, so every test uses its own supplier and products.</summary>
public class PurchaseOrderTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/purchase-orders";
    private const string Suppliers = "/api/admin/suppliers";
    private static string OrderUrl(Guid id) => $"{Url}/{id}";
    private static string ActionUrl(Guid id, string action) => $"{Url}/{id}/{action}";

    private sealed record Arranged(HttpClient Staff, SupplierDto Supplier, AdminProductDto First, AdminProductDto Second)
    {
        public PurchaseOrderRequest Request() => new(
            Supplier.Id, new DateOnly(2027, 1, 15), "Call before delivery.",
            [new PurchaseOrderLineRequest(First.Id, 10, 3.25m), new PurchaseOrderLineRequest(Second.Id, 4, 12.50m)]);
    }

    private static async Task<SupplierDto> CreateSupplierAsync(HttpClient client, string? name = null)
    {
        var response = await client.PostJsonAsync(Suppliers,
            new SupplierRequest(name ?? "Supplier " + Guid.NewGuid().ToString("N")[..10], null, null, null, null, true));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsAsync<SupplierDto>();
    }

    private static async Task DeactivateAsync(HttpClient client, SupplierDto supplier) =>
        (await client.PutJsonAsync($"{Suppliers}/{supplier.Id}", new SupplierRequest(supplier.Name, null, null, null, null, false)))
        .EnsureSuccessStatusCode();

    private async Task<Arranged> ArrangeAsync(HttpClient? staff = null)
    {
        staff ??= await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var first = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var second = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = "Surgical Mask" });
        return new Arranged(staff, await CreateSupplierAsync(staff), first, second);
    }

    private static async Task<PurchaseOrderDto> CreateAsync(HttpClient client, PurchaseOrderRequest request)
    {
        var response = await client.PostJsonAsync(Url, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<PurchaseOrderDto>();
    }

    private static async Task<PurchaseOrderDto> GetAsync(HttpClient client, Guid id) =>
        await (await client.GetAsync(OrderUrl(id))).ReadAsAsync<PurchaseOrderDto>();

    private static async Task<PurchaseOrderDto> ActAsync(HttpClient client, Guid id, string action)
    {
        var response = await client.PostAsync(ActionUrl(id, action), null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsAsync<PurchaseOrderDto>();
    }

    private static async Task<PagedResult<PurchaseOrderSummaryDto>> ListAsync(HttpClient client, string query) =>
        await (await client.GetAsync($"{Url}?{query}")).ReadAsAsync<PagedResult<PurchaseOrderSummaryDto>>();

    /// <summary>Puts an order in a state the API cannot reach until receiving exists.</summary>
    private Task ForceAsync(Guid id, PurchaseOrderStatus status, bool receivedSome = false) =>
        factory.WithDbAsync(async db =>
        {
            var order = await db.PurchaseOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
            order.Status = status;
            if (receivedSome) order.Lines.OrderBy(l => l.Position).First().ReceivedQuantity = 3;
            await db.SaveChangesAsync();
        });

    private Task<List<AuditEntry>> EntriesForAsync(Guid id)
    {
        var targetId = id.ToString();
        return factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().Where(a => a.TargetId == targetId).OrderBy(a => a.At).ToListAsync());
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, string field, string message)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadAsAsync<ValidationProblemDetails>();
        Assert.Equal([message], problem.Errors[field]);
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response, string message)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.ReadAsAsync<ProblemDetails>();
        Assert.Equal(message, problem.Title);
    }

    [Fact]
    public async Task An_order_is_created_as_a_draft_with_its_lines_in_order()
    {
        var a = await ArrangeAsync();

        var response = await a.Staff.PostJsonAsync(Url, a.Request() with { Notes = "  Call before delivery.  " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await response.ReadAsAsync<PurchaseOrderDto>();
        Assert.Equal($"{Url}/{order.Id}", response.Headers.Location?.ToString());
        Assert.Matches("^PO-\\d{4,}$", order.Number);
        Assert.Equal(
            (a.Supplier.Id, a.Supplier.Name, PurchaseOrderStatus.Draft, false),
            (order.SupplierId, order.SupplierName, order.Status, order.ClosedShort));
        Assert.Equal((new DateOnly(2027, 1, 15), "Call before delivery.", 82.50m), (order.ExpectedOn!.Value, order.Notes, order.Total));
        Assert.Equal("Test Staff", order.CreatedBy);
        Assert.Null(order.OrderedAt);
        Assert.Empty(order.Receipts);
        Assert.Equal(
            [(a.First.Id, a.First.Name, a.First.Sku, 10, 3.25m, 0), (a.Second.Id, "Surgical Mask", a.Second.Sku, 4, 12.50m, 0)],
            order.Lines.Select(l => (l.ProductId, l.ProductName, l.Sku, l.Quantity, l.UnitCost, l.ReceivedQuantity)));
        Assert.All(order.Lines, l => Assert.Equal(a.First.TracksExpiry, l.TracksExpiry));

        var read = await GetAsync(a.Staff, order.Id);
        Assert.Equal(order.Lines, read.Lines);
        Assert.Equal((order.Number, order.Total, order.Notes), (read.Number, read.Total, read.Notes));
    }

    [Fact]
    public async Task Numbers_go_up_and_a_unit_cost_is_kept_to_two_decimals()
    {
        var a = await ArrangeAsync();

        var first = await CreateAsync(a.Staff, a.Request());
        var second = await CreateAsync(a.Staff, a.Request() with { Lines = [new(a.First.Id, 1, 1.005m)] });

        Assert.True(int.Parse(second.Number[3..]) > int.Parse(first.Number[3..]));
        Assert.Equal(1.01m, second.Total);
        Assert.Equal(1.01m, (await GetAsync(a.Staff, second.Id)).Lines.Single().UnitCost);
    }

    [Fact]
    public async Task Quantity_cost_and_line_count_limits_are_accepted()
    {
        var a = await ArrangeAsync();
        var products = new List<Guid> { a.First.Id, a.Second.Id };
        for (var i = 0; i < 98; i++)
            products.Add((await TestData.CreateProductAsync(a.Staff, TestData.Product(a.First.CategoryId))).Id);
        var lines = products.Select((id, i) => new PurchaseOrderLineRequest(id, i == 0 ? 1_000_000 : 1, i == 0 ? 10_000_000m : 0m)).ToList();

        var order = await CreateAsync(a.Staff, a.Request() with { Notes = new string('x', 1000), Lines = lines });

        Assert.Equal(100, order.Lines.Count);
        Assert.Equal(10_000_000_000_000m, order.Total);
    }

    [Fact]
    public async Task A_draft_is_replaced_by_an_update()
    {
        var a = await ArrangeAsync();
        var order = await CreateAsync(a.Staff, a.Request());
        var other = await CreateSupplierAsync(a.Staff);

        var response = await a.Staff.PutJsonAsync(OrderUrl(order.Id),
            new PurchaseOrderRequest(other.Id, null, " ", [new(a.Second.Id, 7, 2m)]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsAsync<PurchaseOrderDto>();
        Assert.Equal((order.Number, other.Id, other.Name, 14m), (updated.Number, updated.SupplierId, updated.SupplierName, updated.Total));
        Assert.Null(updated.ExpectedOn);
        Assert.Null(updated.Notes);
        Assert.Equal([(a.Second.Id, 7, 2m)], updated.Lines.Select(l => (l.ProductId, l.Quantity, l.UnitCost)));
        Assert.Equal(updated.Lines, (await GetAsync(a.Staff, order.Id)).Lines);
        Assert.Equal(1, await factory.WithDbAsync(db => db.PurchaseOrderLines.CountAsync(l => l.PurchaseOrderId == order.Id)));
    }

    [Theory]
    [InlineData(PurchaseOrderStatus.Ordered)]
    [InlineData(PurchaseOrderStatus.PartlyReceived)]
    public async Task Editing_a_placed_order_changes_only_the_expected_date_and_notes(PurchaseOrderStatus status)
    {
        var a = await ArrangeAsync();
        var order = await CreateAsync(a.Staff, a.Request());
        await ActAsync(a.Staff, order.Id, "order");
        await ForceAsync(order.Id, status);

        // The supplier and lines are ignored, however wrong they are.
        var response = await a.Staff.PutJsonAsync(OrderUrl(order.Id),
            new PurchaseOrderRequest(Guid.NewGuid(), new DateOnly(2027, 2, 1), "Moved.", []));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsAsync<PurchaseOrderDto>();
        Assert.Equal((new DateOnly(2027, 2, 1), "Moved."), (updated.ExpectedOn!.Value, updated.Notes));
        Assert.Equal((a.Supplier.Id, status, 82.50m), (updated.SupplierId, updated.Status, updated.Total));
        Assert.Equal(order.Lines, updated.Lines);

        await AssertErrorAsync(
            await a.Staff.PutJsonAsync(OrderUrl(order.Id), a.Request() with { Notes = new string('x', 1001) }),
            "notes", "Notes must be 1000 characters or fewer.");
    }

    [Theory]
    [InlineData(PurchaseOrderStatus.Received, "received")]
    [InlineData(PurchaseOrderStatus.Cancelled, "cancelled")]
    public async Task A_finished_order_cannot_be_edited(PurchaseOrderStatus status, string word)
    {
        var a = await ArrangeAsync();
        var order = await CreateAsync(a.Staff, a.Request());
        await ForceAsync(order.Id, status);

        await AssertConflictAsync(
            await a.Staff.PutJsonAsync(OrderUrl(order.Id), a.Request() with { Notes = "New" }),
            $"This order is {word} and can no longer be edited.");
        Assert.Equal("Call before delivery.", (await GetAsync(a.Staff, order.Id)).Notes);
    }

    [Fact]
    public async Task A_draft_can_be_ordered_and_an_ordered_one_cancelled()
    {
        var a = await ArrangeAsync();
        var order = await CreateAsync(a.Staff, a.Request());

        var ordered = await ActAsync(a.Staff, order.Id, "order");
        Assert.Equal(PurchaseOrderStatus.Ordered, ordered.Status);
        Assert.NotNull(ordered.OrderedAt);

        var cancelled = await ActAsync(a.Staff, order.Id, "cancel");
        Assert.Equal(PurchaseOrderStatus.Cancelled, cancelled.Status);
        Assert.Equal(PurchaseOrderStatus.Cancelled, (await GetAsync(a.Staff, order.Id)).Status);
    }

    [Fact]
    public async Task A_draft_can_be_cancelled()
    {
        var a = await ArrangeAsync();
        var order = await CreateAsync(a.Staff, a.Request());

        Assert.Equal(PurchaseOrderStatus.Cancelled, (await ActAsync(a.Staff, order.Id, "cancel")).Status);
    }

    [Fact]
    public async Task A_partly_received_order_can_be_closed_short()
    {
        var a = await ArrangeAsync();
        var order = await CreateAsync(a.Staff, a.Request());
        await ActAsync(a.Staff, order.Id, "order");
        await ForceAsync(order.Id, PurchaseOrderStatus.PartlyReceived, receivedSome: true);

        var closed = await ActAsync(a.Staff, order.Id, "close");

        Assert.Equal((PurchaseOrderStatus.Received, true), (closed.Status, closed.ClosedShort));
        Assert.Equal([3, 0], closed.Lines.Select(l => l.ReceivedQuantity));
        var summary = (await ListAsync(a.Staff, $"search={closed.Number}")).Items.Single(o => o.Id == order.Id);
        Assert.Equal((true, 14, 3), (summary.ClosedShort, summary.OrderedUnits, summary.ReceivedUnits));
    }

    public static TheoryData<string, PurchaseOrderStatus, string> RefusedTransitions()
    {
        const string order = "Only a draft can be marked as ordered. This order is ";
        const string cancel = "Only a draft or ordered order can be cancelled. This order is ";
        const string close = "Only a partly received order can be closed short. This order is ";
        return new()
        {
            { "order", PurchaseOrderStatus.Ordered, order + "ordered." },
            { "order", PurchaseOrderStatus.PartlyReceived, order + "partly received." },
            { "order", PurchaseOrderStatus.Received, order + "received." },
            { "order", PurchaseOrderStatus.Cancelled, order + "cancelled." },
            { "cancel", PurchaseOrderStatus.PartlyReceived, cancel + "partly received." },
            { "cancel", PurchaseOrderStatus.Received, cancel + "received." },
            { "cancel", PurchaseOrderStatus.Cancelled, cancel + "cancelled." },
            { "close", PurchaseOrderStatus.Draft, close + "a draft." },
            { "close", PurchaseOrderStatus.Ordered, close + "ordered." },
            { "close", PurchaseOrderStatus.Received, close + "received." },
            { "close", PurchaseOrderStatus.Cancelled, close + "cancelled." },
        };
    }

    [Theory]
    [MemberData(nameof(RefusedTransitions))]
    public async Task A_transition_the_status_does_not_allow_is_a_conflict(string action, PurchaseOrderStatus from, string message)
    {
        var a = await ArrangeAsync();
        var order = await CreateAsync(a.Staff, a.Request());
        await ForceAsync(order.Id, from);

        await AssertConflictAsync(await a.Staff.PostAsync(ActionUrl(order.Id, action), null), message);

        Assert.Equal(from, (await GetAsync(a.Staff, order.Id)).Status);
        Assert.Single(await EntriesForAsync(order.Id));
    }

    [Fact]
    public async Task Two_callers_ordering_at_once_place_the_order_once()
    {
        var a = await ArrangeAsync();
        for (var i = 0; i < 5; i++)
        {
            var order = await CreateAsync(a.Staff, a.Request());

            var responses = await Task.WhenAll(
                a.Staff.PostAsync(ActionUrl(order.Id, "order"), null), a.Staff.PostAsync(ActionUrl(order.Id, "order"), null));

            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
            Assert.Equal(2, (await EntriesForAsync(order.Id)).Count);
        }
    }

    [Fact]
    public async Task An_unknown_order_is_404()
    {
        var a = await ArrangeAsync();
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await a.Staff.GetAsync(OrderUrl(id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.Staff.PutJsonAsync(OrderUrl(id), a.Request())).StatusCode);
        foreach (var action in new[] { "order", "cancel", "close" })
            Assert.Equal(HttpStatusCode.NotFound, (await a.Staff.PostAsync(ActionUrl(id, action), null)).StatusCode);
    }

    [Fact]
    public async Task An_inactive_supplier_cannot_be_chosen_or_ordered_from()
    {
        var a = await ArrangeAsync();
        var draft = await CreateAsync(a.Staff, a.Request());
        var placed = await CreateAsync(a.Staff, a.Request());
        await ActAsync(a.Staff, placed.Id, "order");
        await DeactivateAsync(a.Staff, a.Supplier);
        const string inactive = "This supplier is inactive.";

        await AssertErrorAsync(await a.Staff.PostJsonAsync(Url, a.Request()), "supplierId", inactive);
        await AssertErrorAsync(await a.Staff.PutJsonAsync(OrderUrl(draft.Id), a.Request()), "supplierId", inactive);
        await AssertConflictAsync(
            await a.Staff.PostAsync(ActionUrl(draft.Id, "order"), null),
            $"{a.Supplier.Name} is inactive. Reactivate the supplier or choose another before ordering.");
        Assert.Equal(PurchaseOrderStatus.Draft, (await GetAsync(a.Staff, draft.Id)).Status);

        // An order already placed with it is unaffected.
        Assert.Equal(HttpStatusCode.OK, (await a.Staff.PutJsonAsync(OrderUrl(placed.Id), a.Request())).StatusCode);
        Assert.Equal(PurchaseOrderStatus.Cancelled, (await ActAsync(a.Staff, placed.Id, "cancel")).Status);
    }

    [Fact]
    public async Task Each_invalid_field_is_refused_on_create_and_on_a_draft_update()
    {
        var a = await ArrangeAsync();
        var draft = await CreateAsync(a.Staff, a.Request());
        var good = a.Request();
        PurchaseOrderRequest Lines(params PurchaseOrderLineRequest[] lines) => good with { Lines = [.. lines] };
        PurchaseOrderRequest Second(PurchaseOrderLineRequest line) => Lines(good.Lines![0], line);
        const string quantity = "Quantity must be a whole number from 1 to 1,000,000.";
        const string cost = "Unit cost must be between 0 and 10,000,000.";
        const string count = "Add 1 to 100 lines.";

        var cases = new (PurchaseOrderRequest Request, string Field, string Message)[]
        {
            (good with { SupplierId = Guid.Empty }, "supplierId", "Choose a supplier."),
            (good with { SupplierId = Guid.NewGuid() }, "supplierId", "Choose a supplier."),
            (good with { Lines = null }, "lines", count),
            (Lines(), "lines", count),
            (Lines([.. Enumerable.Range(0, 101).Select(_ => new PurchaseOrderLineRequest(Guid.NewGuid(), 1, 1m))]), "lines", count),
            (Lines(new PurchaseOrderLineRequest[] { null! }), "lines[0].productId", "Product does not exist."),
            (Second(new(Guid.NewGuid(), 1, 1m)), "lines[1].productId", "Product does not exist."),
            (Second(new(a.First.Id, 1, 1m)), "lines[1].productId", "This product is already on the order."),
            (Second(new(a.Second.Id, 0, 1m)), "lines[1].quantity", quantity),
            (Second(new(a.Second.Id, -1, 1m)), "lines[1].quantity", quantity),
            (Second(new(a.Second.Id, 1_000_001, 1m)), "lines[1].quantity", quantity),
            (Second(new(a.Second.Id, 1, -0.01m)), "lines[1].unitCost", cost),
            (Second(new(a.Second.Id, 1, 10_000_000.01m)), "lines[1].unitCost", cost),
            (good with { Notes = new string('x', 1001) }, "notes", "Notes must be 1000 characters or fewer."),
        };

        var before = await factory.WithDbAsync(db => db.PurchaseOrders.CountAsync());
        foreach (var (request, field, message) in cases)
        {
            await AssertErrorAsync(await a.Staff.PostJsonAsync(Url, request), field, message);
            await AssertErrorAsync(await a.Staff.PutJsonAsync(OrderUrl(draft.Id), request), field, message);
        }
        Assert.Equal(before, await factory.WithDbAsync(db => db.PurchaseOrders.CountAsync()));
        Assert.Equal(draft.Lines, (await GetAsync(a.Staff, draft.Id)).Lines);
    }

    [Fact]
    public async Task The_unit_cost_ceiling_is_the_cost_price_ceiling_setting()
    {
        var owner = await factory.ClientAsync(Roles.SuperAdmin);
        var a = await ArrangeAsync();
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.ProductMaxRetailPrice, "100");

        await AssertErrorAsync(
            await a.Staff.PostJsonAsync(Url, a.Request() with { Lines = [new(a.First.Id, 1, 100.01m)] }),
            "lines[0].unitCost", "Unit cost must be between 0 and 100.");
    }

    [Fact]
    public async Task The_list_is_newest_first_and_filters_searches_and_pages()
    {
        var a = await ArrangeAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var supplier = await CreateSupplierAsync(a.Staff, $"Listed {tag} Trading");
        var request = a.Request() with { SupplierId = supplier.Id };
        var first = await CreateAsync(a.Staff, request);
        var second = await CreateAsync(a.Staff, request);
        var third = await CreateAsync(a.Staff, request);
        await ActAsync(a.Staff, second.Id, "order");

        var all = await ListAsync(a.Staff, $"search={tag.ToUpperInvariant()}");
        Assert.Equal([third.Id, second.Id, first.Id], all.Items.Select(o => o.Id));
        Assert.Equal((3, 1, 20), (all.Total, all.Page, all.PageSize));
        var row = all.Items[0];
        Assert.Equal(
            new PurchaseOrderSummaryDto(third.Id, third.Number, supplier.Name, PurchaseOrderStatus.Draft, false,
                new DateOnly(2027, 1, 15), 82.50m, 14, 0, row.CreatedAt),
            row);

        var ordered = await ListAsync(a.Staff, $"search={tag}&status=Ordered");
        Assert.Equal([second.Id], ordered.Items.Select(o => o.Id));

        var page2 = await ListAsync(a.Staff, $"search={tag}&page=2&pageSize=2");
        Assert.Equal([first.Id], page2.Items.Select(o => o.Id));
        Assert.Equal((3, 2, 2), (page2.Total, page2.Page, page2.PageSize));

        var sequence = int.Parse(first.Number[3..]);
        foreach (var term in new[] { first.Number, first.Number.ToLowerInvariant(), sequence.ToString() })
            Assert.Contains(first.Id, (await ListAsync(a.Staff, $"search={term}&pageSize=100")).Items.Select(o => o.Id));
        Assert.Equal([first.Id], (await ListAsync(a.Staff, $"search={first.Number}")).Items.Select(o => o.Id));
        Assert.Empty((await ListAsync(a.Staff, $"search=nobody-{tag}")).Items);
    }

    [Fact]
    public async Task Product_options_search_name_and_sku_and_return_at_most_twenty()
    {
        var role = await factory.CreateCustomRoleAsync(null, Permissions.Purchasing);
        var buyer = await factory.ClientAsync(role);
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var tag = Guid.NewGuid().ToString("N")[..8];
        for (var i = 20; i >= 0; i--)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Option {tag} {i:00}" });
        var bySku = await TestData.CreateProductAsync(staff, TestData.Product(category.Id, $"ZZ-{tag}") with { Name = "Zinc", CostPrice = 4.75m });

        async Task<List<ProductOptionDto>> OptionsAsync(string search) =>
            await (await buyer.GetAsync($"{Url}/product-options?search={search}")).ReadAsAsync<List<ProductOptionDto>>();

        var named = await OptionsAsync($"option {tag}");
        Assert.Equal(Enumerable.Range(0, 20).Select(i => $"Option {tag} {i:00}"), named.Select(p => p.Name));
        Assert.Equal(
            [new ProductOptionDto(bySku.Id, "Zinc", bySku.Sku, 4.75m, bySku.TracksExpiry)], await OptionsAsync($"zz-{tag}"));
        Assert.Equal(20, (await OptionsAsync("")).Count);
    }

    [Fact]
    public async Task Only_callers_with_purchasing_reach_purchase_orders()
    {
        var a = await ArrangeAsync();
        var existing = await CreateAsync(a.Staff, a.Request());

        async Task<HttpStatusCode[]> StatusesAsync(HttpClient client) =>
        [
            (await client.GetAsync(Url)).StatusCode,
            (await client.GetAsync(OrderUrl(existing.Id))).StatusCode,
            (await client.GetAsync($"{Url}/product-options")).StatusCode,
            (await client.PostJsonAsync(Url, a.Request())).StatusCode,
            (await client.PutJsonAsync(OrderUrl(existing.Id), a.Request())).StatusCode,
            (await client.PostAsync(ActionUrl(existing.Id, "close"), null)).StatusCode,
        ];

        Assert.All(await StatusesAsync(factory.CreateClient()), s => Assert.Equal(HttpStatusCode.Unauthorized, s));
        var without = await factory.CreateCustomRoleAsync(null, Permissions.Products, Permissions.Inquiries);
        foreach (var role in new[] { Roles.Investor, without })
            Assert.All(await StatusesAsync(await factory.ClientAsync(role)), s => Assert.Equal(HttpStatusCode.Forbidden, s));
        var with = await factory.CreateCustomRoleAsync(null, Permissions.Purchasing);
        foreach (var role in new[] { Roles.Staff, Roles.Owner, with })
            Assert.Equal(
                [HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Conflict],
                await StatusesAsync(await factory.ClientAsync(role)));
    }

    [Fact]
    public async Task Every_write_is_audited_with_what_changed()
    {
        var a = await ArrangeAsync(await factory.ClientAsync(Roles.Owner));
        var order = await CreateAsync(a.Staff, a.Request());
        var changed = a.Request() with { Notes = "New", Lines = [new(a.First.Id, 2, 5m)] };
        (await a.Staff.PutJsonAsync(OrderUrl(order.Id), changed)).EnsureSuccessStatusCode();
        // Saving the same values again records nothing and keeps the lines as they are.
        var same = await (await a.Staff.PutJsonAsync(OrderUrl(order.Id), changed)).ReadAsAsync<PurchaseOrderDto>();
        await ActAsync(a.Staff, order.Id, "order");
        await ActAsync(a.Staff, order.Id, "cancel");

        var entries = await EntriesForAsync(order.Id);

        Assert.Equal(
            ["purchase_order.created", "purchase_order.updated", "purchase_order.ordered", "purchase_order.cancelled"],
            entries.Select(e => e.Action));
        Assert.All(entries, e =>
        {
            Assert.Equal((AuditAreas.Purchasing, "PurchaseOrder", order.Number), (e.Area, e.TargetType, e.TargetLabel));
            Assert.NotNull(e.ActorId);
        });
        Assert.Equal($"Created purchase order {order.Number} for {a.Supplier.Name}", entries[0].Summary);
        Assert.Equal($"Edited purchase order {order.Number}", entries[1].Summary);
        Assert.Equal(
            [
                new AuditChange("Notes", "Call before delivery.", "New"),
                new AuditChange($"Line: {a.First.Name} ({a.First.Sku})", "10 at ₱3.25", "2 at ₱5.00"),
                new AuditChange($"Line: Surgical Mask ({a.Second.Sku})", "4 at ₱12.50", null),
            ],
            entries[1].Changes);
        Assert.Equal($"Marked purchase order {order.Number} as ordered", entries[2].Summary);
        Assert.Equal([new AuditChange("Status", "Draft", "Ordered")], entries[2].Changes);
        Assert.Equal($"Cancelled purchase order {order.Number}", entries[3].Summary);
        Assert.Equal([new AuditChange("Status", "Ordered", "Cancelled")], entries[3].Changes);
        Assert.Equal(same.Lines, (await GetAsync(a.Staff, order.Id)).Lines);
    }

    [Fact]
    public async Task A_change_to_the_last_line_of_a_long_order_is_audited()
    {
        var a = await ArrangeAsync();
        var products = new List<AdminProductDto>();
        for (var i = 0; i < 31; i++)
            products.Add(await TestData.CreateProductAsync(a.Staff, TestData.Product(a.First.CategoryId) with { Name = $"Long line {i:00}" }));
        var lines = products.Select(p => new PurchaseOrderLineRequest(p.Id, 1, 1m)).ToList();
        var order = await CreateAsync(a.Staff, a.Request() with { Lines = lines });

        lines[^1] = lines[^1] with { Quantity = 2 };
        (await a.Staff.PutJsonAsync(OrderUrl(order.Id), a.Request() with { Lines = lines })).EnsureSuccessStatusCode();

        var updated = (await EntriesForAsync(order.Id))[1];
        Assert.Equal([new AuditChange($"Line: Long line 30 ({products[^1].Sku})", "1 at ₱1.00", "2 at ₱1.00")], updated.Changes);
    }

    [Fact]
    public async Task Added_lines_and_a_new_line_order_are_audited()
    {
        var a = await ArrangeAsync();
        var first = new PurchaseOrderLineRequest(a.First.Id, 10, 3.25m);
        var second = new PurchaseOrderLineRequest(a.Second.Id, 4, 12.50m);
        var order = await CreateAsync(a.Staff, a.Request() with { Lines = [first] });

        (await a.Staff.PutJsonAsync(OrderUrl(order.Id), a.Request() with { Lines = [first, second] })).EnsureSuccessStatusCode();
        (await a.Staff.PutJsonAsync(OrderUrl(order.Id), a.Request() with { Lines = [second, first] })).EnsureSuccessStatusCode();

        var entries = await EntriesForAsync(order.Id);
        Assert.Equal([new AuditChange($"Line: Surgical Mask ({a.Second.Sku})", null, "4 at ₱12.50")], entries[1].Changes);
        Assert.Equal([new AuditChange("Line order", null, "Changed")], entries[2].Changes);
        Assert.Equal([a.Second.Id, a.First.Id], (await GetAsync(a.Staff, order.Id)).Lines.Select(l => l.ProductId));
    }

    [Fact]
    public async Task Closing_short_and_editing_a_placed_order_are_audited()
    {
        var a = await ArrangeAsync();
        var order = await CreateAsync(a.Staff, a.Request());
        await ActAsync(a.Staff, order.Id, "order");
        (await a.Staff.PutJsonAsync(OrderUrl(order.Id), a.Request() with { ExpectedOn = new DateOnly(2027, 2, 1) })).EnsureSuccessStatusCode();
        await ForceAsync(order.Id, PurchaseOrderStatus.PartlyReceived, receivedSome: true);
        await ActAsync(a.Staff, order.Id, "close");

        var entries = await EntriesForAsync(order.Id);

        Assert.Equal([new AuditChange("Expected date", "2027-01-15", "2027-02-01")], entries[2].Changes);
        Assert.Equal(("purchase_order.closed_short", $"Closed purchase order {order.Number} short"), (entries[3].Action, entries[3].Summary));
        Assert.Equal([new AuditChange("Status", "PartlyReceived", "Received")], entries[3].Changes);
    }
}
