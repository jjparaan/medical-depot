using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class SaleRecordTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string SaleUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/sale";
    private static string DraftUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/sale-draft";

    private static RecordSaleRequest Sell(params (Guid ItemId, int Quantity, decimal Price)[] lines) =>
        new(lines.Select(l => new SaleLineRequest(l.ItemId, l.Quantity, l.Price)).ToList(), PaymentMethod: "Cash");

    private Task<InquiryStatus> InquiryStatusAsync(Guid inquiryId) =>
        factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == inquiryId).Select(i => i.Status).SingleAsync());

    private Task<int> SaleCountAsync(Guid inquiryId) =>
        factory.WithDbAsync(db => db.Sales.CountAsync(s => s.InquiryId == inquiryId));

    [Fact]
    public async Task Recording_a_sale_freezes_price_and_cost_lowers_stock_and_closes_the_inquiry()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 3, Stock: 10, Price: 5.50m, Cost: 3.25m));
        var line = lines[0];

        var response = await staff.PostJsonAsync(SaleUrl(inquiryId), Sell((line.ItemId, 2, 6.00m)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.ReadAsAsync<SaleDto>();
        Assert.Equal(SaleStatus.Completed, sale.Status);
        Assert.Equal(12.00m, sale.Total);
        var saleLine = Assert.Single(sale.Lines);
        Assert.Equal(6.00m, saleLine.UnitPrice);
        Assert.Equal(2, saleLine.Quantity);
        Assert.Equal(8, await SalesSupport.OnHandAsync(staff, line.Product.Id));

        // The cost was frozen from the product (it is never in the response).
        var stored = await factory.WithDbAsync(db => db.SaleLines.SingleAsync(l => l.SaleId == sale.Id));
        Assert.Equal(3.25m, stored.UnitCost);
        var inquiryStatus = await factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == inquiryId).Select(i => i.Status).SingleAsync());
        Assert.Equal(InquiryStatus.Closed, inquiryStatus);
        var movement = await factory.WithDbAsync(db => db.StockMovements.SingleAsync(m => m.ProductId == line.Product.Id && m.Reason == StockReason.Sold));
        Assert.Equal(-2, movement.QuantityChange);
        Assert.StartsWith("Sale of inquiry ", movement.Note);
        Assert.DoesNotContain("UnitCost", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_later_price_edit_does_not_change_a_recorded_line()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 5, Price: 5.50m, Cost: 3.25m));
        var line = lines[0];
        var response = await staff.PostJsonAsync(SaleUrl(inquiryId), Sell((line.ItemId, 2, 5.50m)));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.ReadAsAsync<SaleDto>();

        var edit = await staff.PutJsonAsync($"/api/admin/products/{line.Product.Id}",
            TestData.Product(line.Product.CategoryId, line.Product.Sku) with { Price = 99m, CostPrice = 50m });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var reread = await (await staff.GetAsync($"/api/admin/products/{line.Product.Id}")).ReadAsAsync<AdminProductDto>();
        Assert.Equal(99m, reread.Price);

        var stored = await factory.WithDbAsync(db => db.SaleLines.SingleAsync(l => l.SaleId == sale.Id));
        Assert.Equal(5.50m, stored.UnitPrice);
        Assert.Equal(3.25m, stored.UnitCost);
    }

    [Fact]
    public async Task A_line_with_quantity_zero_is_dropped()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory,
            new SaleLineSpec(Asked: 2, Stock: 5), new SaleLineSpec(Asked: 2, Stock: 5));

        var response = await staff.PostJsonAsync(SaleUrl(inquiryId), Sell((lines[0].ItemId, 1, 5.50m), (lines[1].ItemId, 0, 5.50m)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.ReadAsAsync<SaleDto>();
        var saleLine = Assert.Single(sale.Lines);
        Assert.Equal(lines[0].Product.Id, saleLine.ProductId);
        Assert.Equal(4, await SalesSupport.OnHandAsync(staff, lines[0].Product.Id));
        Assert.Equal(5, await SalesSupport.OnHandAsync(staff, lines[1].Product.Id));
    }

    [Fact]
    public async Task Selling_nothing_is_a_validation_error_keyed_lines()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory,
            new SaleLineSpec(Asked: 2, Stock: 5), new SaleLineSpec(Asked: 2, Stock: 5));

        var response = await staff.PostJsonAsync(SaleUrl(inquiryId), Sell((lines[0].ItemId, 0, 5.50m), (lines[1].ItemId, 0, 5.50m)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"lines\"", await response.Content.ReadAsStringAsync());
        Assert.Equal(5, await SalesSupport.OnHandAsync(staff, lines[0].Product.Id));
        Assert.Equal(5, await SalesSupport.OnHandAsync(staff, lines[1].Product.Id));
        Assert.Equal(InquiryStatus.New, await InquiryStatusAsync(inquiryId));
        Assert.Equal(0, await SaleCountAsync(inquiryId));
    }

    public static TheoryData<int, decimal, string, int> BadNumbers => new()
    {
        { -1, 5.50m, "lines[0].quantity", 0 },
        { 1000, 5.50m, "lines[0].quantity", 0 },
        { 1, -0.01m, "lines[0].unitPrice", 0 },
        { 1, 5.555m, "lines[0].unitPrice", 0 },
        { 1, 10_000_000m, "lines[0].unitPrice", 0 },
        { 1000, 5.50m, "lines[1].quantity", 1 },
        { 1, 5.555m, "lines[1].unitPrice", 1 },
    };

    [Theory]
    [MemberData(nameof(BadNumbers))]
    public async Task Bad_numbers_are_keyed_by_the_requests_line_index(int quantity, decimal price, string key, int badIndex)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory,
            new SaleLineSpec(Asked: 2, Stock: 5), new SaleLineSpec(Asked: 2, Stock: 5));
        var request = Sell((lines[0].ItemId, 1, 5.50m), (lines[1].ItemId, 1, 5.50m));
        request.Lines![badIndex] = new SaleLineRequest(lines[badIndex].ItemId, quantity, price);

        var response = await staff.PostJsonAsync(SaleUrl(inquiryId), request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(key, await response.Content.ReadAsStringAsync());
        Assert.Equal(0, await SaleCountAsync(inquiryId));
        Assert.Equal(5, await SalesSupport.OnHandAsync(staff, lines[0].Product.Id));
    }

    [Fact]
    public async Task An_item_that_is_not_on_the_inquiry_is_rejected()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, _) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 5));

        var response = await staff.PostJsonAsync(SaleUrl(inquiryId), Sell((Guid.NewGuid(), 1, 5.50m)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("lines[0].inquiryItemId", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Not_enough_stock_fails_the_whole_sale_and_names_the_product()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory,
            new SaleLineSpec(Asked: 2, Stock: 5), new SaleLineSpec(Asked: 5, Stock: 2));

        var response = await staff.PostJsonAsync(SaleUrl(inquiryId), Sell((lines[0].ItemId, 2, 5.50m), (lines[1].ItemId, 5, 5.50m)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains(lines[1].Product.Name, body);
        Assert.DoesNotContain(lines[0].Product.Name, body);
        Assert.Contains("On hand: 2", body);
        Assert.Equal(5, await SalesSupport.OnHandAsync(staff, lines[0].Product.Id));
        Assert.Equal(2, await SalesSupport.OnHandAsync(staff, lines[1].Product.Id));
        Assert.Equal(0, await SaleCountAsync(inquiryId));
        Assert.Equal(InquiryStatus.New, await InquiryStatusAsync(inquiryId));
    }

    [Fact]
    public async Task A_second_sale_of_the_same_inquiry_is_a_conflict()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 5));

        var first = await staff.PostJsonAsync(SaleUrl(inquiryId), Sell((lines[0].ItemId, 1, 5.50m)));
        var second = await staff.PostJsonAsync(SaleUrl(inquiryId), Sell((lines[0].ItemId, 1, 5.50m)));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("already sold", await second.Content.ReadAsStringAsync());
        Assert.Equal(4, await SalesSupport.OnHandAsync(staff, lines[0].Product.Id));
        Assert.Equal(1, await SaleCountAsync(inquiryId));
    }

    [Fact]
    public async Task Any_status_can_be_sold()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 5));
        var closed = await staff.PutJsonAsync($"/api/admin/inquiries/{inquiryId}/status", new UpdateInquiryStatusRequest(InquiryStatus.Closed));
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);

        var response = await staff.PostJsonAsync(SaleUrl(inquiryId), Sell((lines[0].ItemId, 1, 5.50m)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_inquiry_is_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var unknown = Guid.NewGuid();

        var draft = await staff.GetAsync(DraftUrl(unknown));
        var sale = await staff.PostJsonAsync(SaleUrl(unknown), Sell((Guid.NewGuid(), 1, 5.50m)));

        Assert.Equal(HttpStatusCode.NotFound, draft.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, sale.StatusCode);
    }

    [Fact]
    public async Task Two_parallel_sales_of_the_last_unit_leave_exactly_one_winner()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (firstInquiry, firstLines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 1));
        var product = firstLines[0].Product;

        var created = await factory.CreateClient().PostJsonAsync("/api/inquiries", new CreateInquiryRequest(
            "Jose Rizal", "0917 765 4321", null, null, [new InquiryItemRequest(product.Id, 1)]));
        created.EnsureSuccessStatusCode();
        var secondInquiry = (await created.ReadAsAsync<InquiryCreatedDto>()).Id;
        var secondItemId = await factory.WithDbAsync(db =>
            db.Inquiries.Where(i => i.Id == secondInquiry).SelectMany(i => i.Items).Select(x => x.Id).SingleAsync());

        var responses = await Task.WhenAll(
            staff.PostJsonAsync(SaleUrl(firstInquiry), Sell((firstLines[0].ItemId, 1, 5.50m))),
            staff.PostJsonAsync(SaleUrl(secondInquiry), Sell((secondItemId, 1, 5.50m))));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(0, await SalesSupport.OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task Sale_draft_returns_current_price_and_stock_without_cost()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory,
            new SaleLineSpec(Asked: 2, Stock: 10, Price: 5.50m, Cost: 3.25m),
            new SaleLineSpec(Asked: 4, Stock: 7, Price: 12.00m, Cost: 8.00m));

        var response = await staff.GetAsync(DraftUrl(inquiryId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("cost", raw, StringComparison.OrdinalIgnoreCase);
        var draft = System.Text.Json.JsonSerializer.Deserialize<SaleDraftDto>(raw, HttpExtensions.Json)!;
        Assert.Equal(2, draft.Items.Count);
        var first = draft.Items.Single(i => i.InquiryItemId == lines[0].ItemId);
        Assert.Equal(new SaleDraftItemDto(lines[0].ItemId, lines[0].Product.Id, lines[0].Product.Name, 2, 5.50m, 10, true), first);
        var second = draft.Items.Single(i => i.InquiryItemId == lines[1].ItemId);
        Assert.Equal(new SaleDraftItemDto(lines[1].ItemId, lines[1].Product.Id, lines[1].Product.Name, 4, 12.00m, 7, true), second);

        var sold = await staff.PostJsonAsync($"/api/admin/products/{lines[0].Product.Id}/stock-movements",
            new StockMovementRequest(-4, StockReason.Sold, null));
        Assert.Equal(HttpStatusCode.Created, sold.StatusCode);
        var after = (await (await staff.GetAsync(DraftUrl(inquiryId))).ReadAsAsync<SaleDraftDto>())
            .Items.Single(i => i.InquiryItemId == lines[0].ItemId);
        Assert.Equal(6, after.OnHand);
    }

    [Fact]
    public async Task Staff_without_inquiries_cannot_record_or_read_a_draft()
    {
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 5));
        var role = await factory.CreateCustomRoleAsync(null, "products");
        var client = await factory.ClientAsync(role);

        var draft = await client.GetAsync(DraftUrl(inquiryId));
        var sale = await client.PostJsonAsync(SaleUrl(inquiryId), Sell((lines[0].ItemId, 1, 5.50m)));

        Assert.Equal(HttpStatusCode.Forbidden, draft.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, sale.StatusCode);
        Assert.Equal(0, await SaleCountAsync(inquiryId));
    }
}
