using System.Net;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// The audit entries the batch feature writes: editing a batch, a tracked product's stock movement (with its lot), and turning
/// expiry tracking on over existing stock. Each test narrows to its own entries by target (product) id.
/// </summary>
public class BatchAuditTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<List<AuditEntry>> EntriesForAsync(Guid productId)
    {
        var id = productId.ToString();
        return await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().Where(a => a.TargetId == id).OrderBy(a => a.At).ToListAsync());
    }

    private static ProductRequest AsRequest(AdminProductDto p, bool tracks) => new(
        p.Sku, p.Name, p.GenericName, p.Manufacturer, p.Description, p.CategoryId, p.ProductType, p.Price, p.CostPrice,
        p.IsPrescriptionOnly, p.IsPublished, p.ImageUrl, p.ReorderLevel, tracks);

    [Fact]
    public async Task Editing_a_batch_writes_one_stock_entry_with_the_lot_and_expiry_changes()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        var oldExpiry = BatchSupport.Today.AddDays(30);
        var newExpiry = BatchSupport.Today.AddDays(90);
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", oldExpiry);
        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));

        var response = await staff.PutJsonAsync($"{BatchSupport.BatchesUrl(product.Id)}/{batch.Id}", new BatchRequest("B2", newExpiry));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(product.Id), e => e.Action == "batch.updated");
        Assert.Equal(AuditAreas.Stock, entry.Area);
        Assert.Equal($"Edited batch B2 of {product.Name}", entry.Summary);
        Assert.Equal(("Product", product.Id.ToString(), product.Name), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Equal(
            [("Lot number", "A1", "B2"), ("Expiry date", oldExpiry.ToString("yyyy-MM-dd"), newExpiry.ToString("yyyy-MM-dd"))],
            entry.Changes.Select(c => (c.Field, c.Before, c.After)));
    }

    [Fact]
    public async Task Renaming_a_lot_only_in_letter_case_still_records_the_change()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        var expiry = BatchSupport.Today.AddDays(30);
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", expiry);
        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));

        var response = await staff.PutJsonAsync($"{BatchSupport.BatchesUrl(product.Id)}/{batch.Id}", new BatchRequest("a1", expiry));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(product.Id), e => e.Action == "batch.updated");
        var change = Assert.Single(entry.Changes);
        Assert.Equal(("Lot number", "A1", "a1"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public async Task A_tracked_products_stock_movement_names_the_lot_in_its_entry()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);

        var response = await BatchSupport.ReceiveAsync(staff, product.Id, 5, "LOT-7", BatchSupport.Today.AddDays(60));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(product.Id), e => e.Action == "stock.moved");
        Assert.Equal(AuditAreas.Stock, entry.Area);
        Assert.Equal($"Received: +5 × {product.Name} (lot LOT-7)", entry.Summary);
    }

    [Fact]
    public async Task Turning_tracking_on_over_stock_records_the_setting_and_the_opening_batch()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 12);

        var response = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(product.Id), e => e.Action == "product.updated");
        Assert.Equal(AuditAreas.Products, entry.Area);
        var me = await (await staff.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>();
        Assert.Equal((me.Id, me.FullName), (entry.ActorId, entry.ActorName));
        Assert.Equal(
            [("Tracks expiry", "No", "Yes"), ("Opening batch", null, "12 units")],
            entry.Changes.Select(c => (c.Field, c.Before, c.After)));
    }
}
