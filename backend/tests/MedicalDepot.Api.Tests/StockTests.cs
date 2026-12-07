using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Endpoints;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inventory;

namespace MedicalDepot.Api.Tests;

public class StockTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string Url(Guid productId) => $"/api/admin/products/{productId}/stock-movements";

    private static StockMovementRequest Move(int quantity, StockReason reason, string? note = null) =>
        new(quantity, reason, note);

    private async Task<(HttpClient Staff, AdminProductDto Product)> ArrangeAsync()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        return (staff, product);
    }

    private static async Task<int> OnHandAsync(HttpClient staff, Guid productId) =>
        (await (await staff.GetAsync($"/api/admin/products/{productId}")).ReadAsAsync<AdminProductDto>()).StockOnHand;

    [Fact]
    public async Task Receiving_then_selling_updates_stock_on_hand()
    {
        var (staff, product) = await ArrangeAsync();

        var received = await staff.PostJsonAsync(Url(product.Id), Move(10, StockReason.Received, "Initial delivery"));
        var sold = await staff.PostJsonAsync(Url(product.Id), Move(-3, StockReason.Sold));

        Assert.Equal(HttpStatusCode.Created, received.StatusCode);
        Assert.Equal(HttpStatusCode.Created, sold.StatusCode);
        Assert.Equal(7, await OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task Selling_more_than_on_hand_is_rejected_and_changes_nothing()
    {
        var (staff, product) = await ArrangeAsync();
        await staff.PostJsonAsync(Url(product.Id), Move(2, StockReason.Received));

        var response = await staff.PostJsonAsync(Url(product.Id), Move(-3, StockReason.Sold));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("quantityChange", body);
        Assert.Contains("On hand: 2", body);
        Assert.Equal(2, await OnHandAsync(staff, product.Id));
    }

    [Theory]
    [InlineData(StockReason.Received, -1)]
    [InlineData(StockReason.Returned, -1)]
    [InlineData(StockReason.Sold, 1)]
    [InlineData(StockReason.Damaged, 1)]
    [InlineData(StockReason.Expired, 1)]
    public async Task Quantity_sign_must_match_the_reason(StockReason reason, int quantity)
    {
        var (staff, product) = await ArrangeAsync();
        await TestData.AddStockAsync(factory, product.Id, 100);

        var response = await staff.PostJsonAsync(Url(product.Id), Move(quantity, reason));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("quantityChange", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Zero_quantity_is_rejected()
    {
        var (staff, product) = await ArrangeAsync();

        var response = await staff.PostJsonAsync(Url(product.Id), Move(0, StockReason.Adjustment));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Adjustments_may_be_positive_or_negative()
    {
        var (staff, product) = await ArrangeAsync();

        await staff.PostJsonAsync(Url(product.Id), Move(5, StockReason.Adjustment, "Stock count"));
        var down = await staff.PostJsonAsync(Url(product.Id), Move(-2, StockReason.Adjustment, "Recount"));

        Assert.Equal(HttpStatusCode.Created, down.StatusCode);
        Assert.Equal(3, await OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task History_is_newest_first_and_records_who_made_the_change()
    {
        var (staff, product) = await ArrangeAsync();
        await staff.PostJsonAsync(Url(product.Id), Move(10, StockReason.Received, "first"));
        await staff.PostJsonAsync(Url(product.Id), Move(-1, StockReason.Sold, "second"));

        var history = await (await staff.GetAsync(Url(product.Id))).ReadAsAsync<List<StockMovementDto>>();

        Assert.Equal(new[] { "second", "first" }, history.Select(h => h.Note));
        Assert.All(history, h => Assert.Equal("Test Staff", h.CreatedBy));
    }

    [Fact]
    public async Task Unknown_product_returns_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var url = Url(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, (await staff.PostJsonAsync(url, Move(1, StockReason.Received))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Investors_are_forbidden_and_anonymous_is_unauthorized()
    {
        var (_, product) = await ArrangeAsync();
        var investor = await factory.ClientAsync(Roles.Investor);

        Assert.Equal(HttpStatusCode.Forbidden, (await investor.GetAsync(Url(product.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await investor.PostJsonAsync(Url(product.Id), Move(1, StockReason.Received))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Url(product.Id))).StatusCode);
    }

    [Fact]
    public async Task Concurrent_sales_can_never_drive_stock_below_zero()
    {
        var (staff, product) = await ArrangeAsync();
        await TestData.AddStockAsync(factory, product.Id, 3);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => staff.PostJsonAsync(Url(product.Id), Move(-1, StockReason.Sold))));

        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        Assert.Equal(0, await OnHandAsync(staff, product.Id));
    }
}
