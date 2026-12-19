using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class TracksExpiryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static ProductRequest AsRequest(AdminProductDto p, bool tracks) => new(
        p.Sku, p.Name, p.GenericName, p.Manufacturer, p.Description, p.CategoryId, p.ProductType, p.Price, p.CostPrice,
        p.IsPrescriptionOnly, p.IsPublished, p.ImageUrl, p.ReorderLevel, tracks);

    [Fact]
    public async Task A_product_does_not_track_expiry_unless_asked()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);

        var plain = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var tracked = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { TracksExpiry = true });

        Assert.False(plain.TracksExpiry);
        Assert.True(tracked.TracksExpiry);
    }

    [Fact(Skip = "enabled in Task 3 (reads the batches endpoint)")]
    public async Task Turning_tracking_on_moves_the_stock_on_hand_into_an_opening_batch_without_changing_it()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 12);

        var response = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsAsync<AdminProductDto>();
        Assert.True(updated.TracksExpiry);
        Assert.Equal(12, updated.StockOnHand);
        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));
        Assert.Equal("OPENING", batch.LotNumber);
        Assert.Null(batch.ExpiryDate);
        Assert.Equal(12, batch.Quantity);
        Assert.Equal(BatchStatus.Ok, batch.Status);
    }

    [Fact(Skip = "enabled in Task 3 (reads the batches endpoint)")]
    public async Task Turning_tracking_on_with_no_stock_creates_no_batch()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);

        await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, true));

        Assert.Empty(await BatchSupport.BatchesAsync(staff, product.Id));
    }

    // Ledger-level checks of the same behaviour, which do not need the batches endpoint (Task 3).

    [Fact]
    public async Task Turning_tracking_on_writes_two_opposite_adjustments_and_keeps_stock_on_hand()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 12);

        var response = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsAsync<AdminProductDto>();
        Assert.True(updated.TracksExpiry);
        Assert.Equal(12, updated.StockOnHand);
        Assert.Equal(new Dictionary<string, int> { ["OPENING"] = 12 }, await BatchSupport.BalancesAsync(factory, product.Id));
        var batch = await factory.WithDbAsync(db => db.StockBatches.SingleAsync(b => b.ProductId == product.Id));
        Assert.Null(batch.ExpiryDate);
        var adjustments = await factory.WithDbAsync(db => db.StockMovements
            .Where(m => m.ProductId == product.Id && m.Reason == StockReason.Adjustment).OrderBy(m => m.QuantityChange).ToListAsync());
        Assert.Equal([-12, 12], adjustments.Select(m => m.QuantityChange));
        Assert.Null(adjustments[0].BatchId);
        Assert.Equal(batch.Id, adjustments[1].BatchId);
    }

    [Fact]
    public async Task Turning_tracking_on_with_no_stock_adds_no_batch_or_movement()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);

        var response = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await BatchSupport.BalancesAsync(factory, product.Id));
        Assert.Equal(0, await factory.WithDbAsync(db => db.StockMovements.CountAsync(m => m.ProductId == product.Id)));
    }

    [Fact(Skip = "enabled in Task 3")]
    public async Task Turning_tracking_off_is_refused_while_a_batch_has_stock_and_allowed_when_all_are_empty()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "L1", BatchSupport.Today.AddDays(30));

        var refused = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, false));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("Move or write off the stock in its batches first.", await refused.Content.ReadAsStringAsync());

        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));
        var empty = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id),
            new StockMovementRequest(-5, StockReason.Damaged, null, BatchId: batch.Id));
        Assert.Equal(HttpStatusCode.Created, empty.StatusCode);

        var allowed = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, false));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.False((await allowed.ReadAsAsync<AdminProductDto>()).TracksExpiry);
    }
}
