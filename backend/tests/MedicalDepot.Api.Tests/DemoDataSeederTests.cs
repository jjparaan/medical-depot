using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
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
        });

        var catalogue = await (await factory.CreateClient().GetAsync("/api/catalog/products?pageSize=48"))
            .ReadAsAsync<PagedResult<CatalogProductDto>>();
        Assert.Equal(11, catalogue.Total);
        Assert.Contains(catalogue.Items, p => !p.InStock); // at least one out-of-stock item to exercise the UI
    }
}
