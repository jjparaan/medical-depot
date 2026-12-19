using System.Net;
using MedicalDepot.Application.Dashboard;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;

namespace MedicalDepot.Api.Tests;

public class DashboardSummaryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Summary_aggregates_inventory_value_stock_health_and_open_inquiries()
    {
        var now = DateTimeOffset.UtcNow;
        await factory.WithDbAsync(async db =>
        {
            var category = new Category { Name = "Cat", Slug = "cat" };
            db.Categories.Add(category);

            Product Make(string sku, decimal price, decimal cost, int reorder, bool published) => new()
            {
                Sku = sku, Name = $"Product {sku}", Slug = sku.ToLowerInvariant(), CategoryId = category.Id,
                ProductType = ProductType.Pharmacy, Price = price, CostPrice = cost, ReorderLevel = reorder,
                IsPublished = published, CreatedAt = now, UpdatedAt = now,
            };
            StockMovement Stock(Product p, int qty) => new()
            {
                ProductId = p.Id, QuantityChange = qty, Reason = StockReason.Received, CreatedBy = "t", CreatedAt = now,
            };

            var a = Make("A", price: 15m, cost: 10m, reorder: 5, published: true);    // 10 in stock: healthy
            var b = Make("B", price: 30m, cost: 20m, reorder: 5, published: true);    // 5 in stock: low (== reorder)
            var c = Make("C", price: 150m, cost: 100m, reorder: 2, published: false); // 0 in stock: low and out
            db.Products.AddRange(a, b, c);
            db.StockMovements.AddRange(Stock(a, 12), Stock(a, -2), Stock(b, 5));

            var today = PhilippineTime.DateOf(now);
            db.Inquiries.AddRange(
                new Inquiry { CustomerName = "n1", Phone = "1", Status = InquiryStatus.New, CreatedAt = now, FollowUpOn = today.AddDays(-1) },
                new Inquiry { CustomerName = "n2", Phone = "2", Status = InquiryStatus.Contacted, CreatedAt = now, FollowUpOn = today.AddDays(1) },
                new Inquiry { CustomerName = "n3", Phone = "3", Status = InquiryStatus.Closed, CreatedAt = now, FollowUpOn = today.AddDays(-1) });
            await db.SaveChangesAsync();
        });
        var owner = await factory.ClientAsync(Roles.Owner);

        var response = await owner.GetAsync("/api/admin/dashboard/summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await response.ReadAsAsync<DashboardSummary>();
        Assert.Equal(3, summary.TotalProducts);
        Assert.Equal(2, summary.PublishedProducts);
        Assert.Equal(15, summary.UnitsOnHand);
        Assert.Equal(200m, summary.InventoryCostValue);   // 10*10 + 5*20 + 0*100
        Assert.Equal(300m, summary.InventoryRetailValue); // 10*15 + 5*30 + 0*150
        Assert.Equal(2, summary.LowStockCount);
        Assert.Equal(1, summary.OutOfStockCount);
        Assert.Equal(2, summary.OpenInquiries);
        Assert.Equal(1, summary.FollowUpsDue); // n1 is overdue; n2 is tomorrow; n3 is closed
        Assert.Equal(new[] { "C", "B" }, summary.LowStock.Select(l => l.Sku)); // C: 0-2 = -2, B: 5-5 = 0
        Assert.Equal(0, summary.LowStock[0].StockOnHand);
        Assert.Equal(2, summary.LowStock[0].ReorderLevel);
    }

    [Fact]
    public async Task Owner_and_investor_can_read_but_staff_and_anonymous_cannot()
    {
        const string url = "/api/admin/dashboard/summary";

        Assert.Equal(HttpStatusCode.OK, (await (await factory.ClientAsync(Roles.Owner)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await factory.ClientAsync(Roles.Investor)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Staff)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
    }
}

public class DashboardEmptyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Empty_database_returns_zeroes_and_an_empty_low_stock_list()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var summary = await (await owner.GetAsync("/api/admin/dashboard/summary")).ReadAsAsync<DashboardSummary>();

        Assert.Equal(0, summary.TotalProducts);
        Assert.Equal(0, summary.UnitsOnHand);
        Assert.Equal(0m, summary.InventoryCostValue);
        Assert.Equal(0, summary.OpenInquiries);
        Assert.Equal(0, summary.FollowUpsDue);
        Assert.Empty(summary.LowStock);
    }
}
