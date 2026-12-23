using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class PurchasingPersistenceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Orders_draw_their_numbers_from_the_database_sequence_and_keep_their_lines()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var supplier = new Supplier { Name = "Persisted", NameKey = "PERSISTED", CreatedAt = DateTimeOffset.UtcNow };
        PurchaseOrder NewOrder() => new()
        {
            SupplierId = supplier.Id,
            CreatedBy = "test",
            CreatedAt = DateTimeOffset.UtcNow,
            Lines = [new PurchaseOrderLine { ProductId = product.Id, Quantity = 2, UnitCost = 3.25m }],
        };
        var first = NewOrder();
        var second = NewOrder();

        await factory.WithDbAsync(async db =>
        {
            db.Suppliers.Add(supplier);
            db.PurchaseOrders.Add(first);
            await db.SaveChangesAsync();
            db.PurchaseOrders.Add(second);
            await db.SaveChangesAsync();
        });

        var saved = await factory.WithDbAsync(db =>
            db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).OrderBy(o => o.Sequence).ToListAsync());
        Assert.Equal([first.Id, second.Id], saved.Select(o => o.Id));
        Assert.True(saved[0].Sequence > 0 && saved[1].Sequence > saved[0].Sequence);
        Assert.All(saved, o => Assert.Equal((PurchaseOrderStatus.Draft, 1), (o.Status, o.Lines.Count)));
    }
}
