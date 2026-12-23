using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Purchasing;
using MedicalDepot.Infrastructure.Seeding;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class DemoDataSeederTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Seeding_creates_a_realistic_catalogue_and_is_idempotent()
    {
        await factory.WithDbAsync(db => DemoDataSeeder.SeedAsync(db, TimeProvider.System));
        await factory.WithDbAsync(db => DemoDataSeeder.SeedAsync(db, TimeProvider.System)); // second run must be a no-op

        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(5, await db.Categories.CountAsync());
            Assert.Equal(12, await db.Products.CountAsync());
            Assert.Equal(11, await db.Products.CountAsync(p => p.IsPublished));
            Assert.Equal(1, await db.Products.CountAsync(p => p.IsPrescriptionOnly));
            Assert.Equal(2, await db.Inquiries.CountAsync());
            Assert.True(await db.StockMovements.AnyAsync());

            Assert.Equal(2, await db.Suppliers.CountAsync());
            var order = await db.PurchaseOrders.Include(o => o.Lines).SingleAsync();
            Assert.Equal(PurchaseOrderStatus.Ordered, order.Status);
            Assert.NotNull(order.OrderedAt);
            Assert.NotEmpty(order.Lines);
            Assert.All(order.Lines, l => Assert.Equal(0, l.ReceivedQuantity));
        });

        var catalogue = await (await factory.CreateClient().GetAsync("/api/catalog/products?pageSize=48"))
            .ReadAsAsync<PagedResult<CatalogProductDto>>();
        Assert.Equal(11, catalogue.Total);
        Assert.Contains(catalogue.Items, p => !p.InStock); // at least one out-of-stock item to exercise the UI
    }

    [Fact]
    public async Task Tracked_demo_products_have_batches_that_add_up_and_cover_expired_soon_and_fine()
    {
        await factory.WithDbAsync(db => DemoDataSeeder.SeedAsync(db, TimeProvider.System));

        await factory.WithDbAsync(async db =>
        {
            var tracked = await db.Products.Where(p => p.TracksExpiry).ToListAsync();
            Assert.NotEmpty(tracked);
            foreach (var p in tracked)
                Assert.Equal(
                    await db.StockMovements.Where(m => m.ProductId == p.Id).SumAsync(m => (int?)m.QuantityChange) ?? 0,
                    await db.StockMovements.Where(m => m.ProductId == p.Id && m.BatchId != null).SumAsync(m => (int?)m.QuantityChange) ?? 0);

            var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
            var dates = await db.StockBatches.Select(b => b.ExpiryDate).ToListAsync();
            Assert.Contains(dates, d => d < today);
            Assert.Contains(dates, d => d >= today && d <= today.AddDays(90));
            Assert.Contains(dates, d => d > today.AddDays(90));
        });
    }
}
