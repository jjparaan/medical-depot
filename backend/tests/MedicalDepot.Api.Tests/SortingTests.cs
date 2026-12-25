using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Purchasing;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Purchasing;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>The <c>sort</c> and <c>dir</c> parameters of every paged admin list.</summary>
public class SortingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly DateTimeOffset Day = new(2026, 11, 2, 4, 0, 0, TimeSpan.Zero);

    /// <summary>The list as one string of single-letter labels, read page by page (two a page) so the order must hold over the whole result.</summary>
    private static async Task<string> OrderAsync<T>(HttpClient client, string url, Func<T, string> label)
    {
        var labels = new List<string>();
        for (var page = 1; ; page++)
        {
            var result = await ReportsSupport.GetAsync<PagedResult<T>>(client, $"{url}&page={page}&pageSize=2");
            labels.AddRange(result.Items.Select(label));
            if (result.Items.Count == 0 || labels.Count >= result.Total) return string.Concat(labels);
        }
    }

    [Theory]
    [InlineData("/api/admin/products")]
    [InlineData("/api/admin/purchase-orders")]
    [InlineData("/api/admin/audit")]
    [InlineData("/api/admin/sales")]
    [InlineData("/api/admin/cash-counts")]
    public async Task An_unknown_column_or_direction_is_refused(string url)
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        Assert.Equal(["sort"], (await ReportsSupport.BadRequestErrorsAsync(owner, $"{url}?sort=costPrice")).Keys);
        Assert.Equal(["dir"], (await ReportsSupport.BadRequestErrorsAsync(owner, $"{url}?dir=up")).Keys);
    }

    [Fact]
    public async Task Products_sort_by_each_column()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var key = Guid.NewGuid().ToString("N")[..8];
        var one = await TestData.CreateCategoryAsync(staff, $"One {key}");
        var two = await TestData.CreateCategoryAsync(staff, $"Two {key}");
        async Task AddAsync(string letter, Guid category, string sku, decimal price, int stock)
        {
            var product = await TestData.CreateProductAsync(staff,
                TestData.Product(category, $"{sku}-{key}") with { Name = $"{letter} {key}", Price = price });
            if (stock > 0) await TestData.AddStockAsync(factory, product.Id, stock);
        }
        await AddAsync("C", one.Id, "S1", 5m, 10);
        await AddAsync("A", two.Id, "S3", 9m, 0);
        await AddAsync("B", one.Id, "S2", 5m, 9);
        Task<string> Order(string query) =>
            OrderAsync<AdminProductDto>(staff, $"/api/admin/products?search={key}{query}", p => p.Name[..1]);

        Assert.Equal("ABC", await Order(""));
        Assert.Equal("ABC", await Order("&sort=name"));
        Assert.Equal("CBA", await Order("&sort=NAME&dir=DESC"));
        Assert.Equal("CBA", await Order("&sort=sku&dir=asc"));
        Assert.Equal("ABC", await Order("&sort=sku&dir=desc"));
        Assert.Equal("BCA", await Order("&sort=category"));
        Assert.Equal("ABC", await Order("&sort=category&dir=desc"));
        Assert.Equal("BCA", await Order("&sort=price"));
        Assert.Equal("ABC", await Order("&sort=price&dir=desc"));
        Assert.Equal("ABC", await Order("&sort=stock"));
        Assert.Equal("CBA", await Order("&sort=stock&dir=desc"));
    }

    [Fact]
    public async Task Purchase_orders_sort_by_each_column()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var key = Guid.NewGuid().ToString("N")[..8];
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 0);
        async Task<PurchaseOrderDto> AddAsync(string supplier, DateOnly? expected, decimal cost)
        {
            var created = await staff.PostJsonAsync("/api/admin/suppliers", new SupplierRequest($"{supplier} {key}", null, null, null, null));
            created.EnsureSuccessStatusCode();
            var response = await staff.PostJsonAsync("/api/admin/purchase-orders", new PurchaseOrderRequest(
                (await created.ReadAsAsync<SupplierDto>()).Id, expected, null, [new PurchaseOrderLineRequest(product.Id, 2, cost)]));
            response.EnsureSuccessStatusCode();
            return await response.ReadAsAsync<PurchaseOrderDto>();
        }
        // Made in the order b, C, A: the supplier order ignores case.
        var b = await AddAsync("b", new DateOnly(2027, 1, 5), 20m);
        var c = await AddAsync("C", null, 100m);
        await AddAsync("A", new DateOnly(2027, 1, 3), 3m);
        await factory.WithDbAsync(async db =>
        {
            // Alphabetically Cancelled comes before Draft; in the life of an order it comes last.
            await db.PurchaseOrders.Where(o => o.Id == b.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, PurchaseOrderStatus.Cancelled));
            await db.PurchaseOrders.Where(o => o.Id == c.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, PurchaseOrderStatus.Ordered));
        });
        Task<string> Order(string query) => OrderAsync<PurchaseOrderSummaryDto>(
            staff, $"/api/admin/purchase-orders?search={key}{query}", o => o.SupplierName[..1].ToUpperInvariant());

        Assert.Equal("ACB", await Order(""));
        Assert.Equal("ACB", await Order("&sort=created&dir=desc"));
        Assert.Equal("BCA", await Order("&sort=created"));
        Assert.Equal("BCA", await Order("&sort=number"));
        Assert.Equal("ACB", await Order("&sort=number&dir=desc"));
        Assert.Equal("ABC", await Order("&sort=supplier"));
        Assert.Equal("CBA", await Order("&sort=supplier&dir=desc"));
        Assert.Equal("ACB", await Order("&sort=status"));
        Assert.Equal("BCA", await Order("&sort=status&dir=desc"));
        Assert.Equal("ABC", await Order("&sort=expected"));
        Assert.Equal("BAC", await Order("&sort=expected&dir=desc")); // no date is last either way
        Assert.Equal("ABC", await Order("&sort=total"));
        Assert.Equal("CBA", await Order("&sort=total&dir=desc"));
    }

    [Fact]
    public async Task Audit_entries_sort_by_each_column()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var key = "k" + Guid.NewGuid().ToString("N");
        AuditEntry Entry(string summary, int minute, string area, string? actor) => new()
        {
            At = Day.AddMinutes(minute), Area = area, Action = "test", Summary = $"{summary} {key}", ActorName = actor,
        };
        await factory.WithDbAsync(async db =>
        {
            db.AuditEntries.AddRange(
                Entry("b", 1, AuditAreas.Users, "ana"),
                Entry("C", 2, AuditAreas.Products, null),
                Entry("A", 3, AuditAreas.Products, "Ben"));
            await db.SaveChangesAsync();
        });
        Task<string> Order(string query) =>
            OrderAsync<AuditEntryDto>(owner, $"/api/admin/audit?search={key}{query}", a => a.Summary[..1].ToUpperInvariant());

        Assert.Equal("ACB", await Order(""));
        Assert.Equal("BCA", await Order("&sort=at&dir=asc"));
        Assert.Equal("ACB", await Order("&sort=at&dir=desc"));
        Assert.Equal("ACB", await Order("&sort=area"));
        Assert.Equal("BAC", await Order("&sort=area&dir=desc")); // equal areas stay newest first
        Assert.Equal("ABC", await Order("&sort=details"));
        Assert.Equal("CBA", await Order("&sort=details&dir=desc"));
        Assert.Equal("BAC", await Order("&sort=by"));
        Assert.Equal("ABC", await Order("&sort=by&dir=desc")); // nobody known is last either way
    }

    [Fact]
    public async Task Sales_sort_by_each_column()
    {
        await factory.WithDbAsync(db => db.Sales.ExecuteDeleteAsync());
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await WalkInSupport.ProductAsync(factory, owner, stock: 50);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 5));
        var fromInquiry = await owner.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 2, 5m)], PaymentMethod: "Cash"));
        fromInquiry.EnsureSuccessStatusCode();
        var i = await fromInquiry.ReadAsAsync<SaleDto>(); // Maria Santos, 2 units, 10.00
        var p = await WalkInSupport.RecordAsync(owner, WalkInSupport.Sale("Phone", "ana", (product.Id, 1, 30m)));
        var w = await WalkInSupport.RecordAsync(owner, WalkInSupport.Sale("WalkIn", null, (product.Id, 3, 1m)));
        await factory.WithDbAsync(async db =>
        {
            var order = 0;
            foreach (var (id, status, by) in new[]
                     {
                         (i.Id, SaleStatus.Completed, "bea"), (p.Id, SaleStatus.Voided, "Carl"), (w.Id, SaleStatus.Completed, "Al"),
                     })
            {
                var soldAt = Day.AddMinutes(order++);
                await db.Sales.Where(s => s.Id == id).ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.SoldAt, soldAt).SetProperty(x => x.Status, status).SetProperty(x => x.SoldBy, by));
            }
        });
        Task<string> Order(string query) =>
            OrderAsync<SaleSummaryDto>(owner, $"/api/admin/sales?period=all{query}", s => s.Source.ToString()[..1]);

        Assert.Equal("WPI", await Order(""));
        Assert.Equal("IPW", await Order("&sort=soldAt"));
        Assert.Equal("WPI", await Order("&sort=soldat&dir=desc"));
        Assert.Equal("PIW", await Order("&sort=customer"));
        Assert.Equal("IPW", await Order("&sort=customer&dir=desc")); // no name is last either way
        Assert.Equal("IPW", await Order("&sort=source"));
        Assert.Equal("WPI", await Order("&sort=source&dir=desc"));
        Assert.Equal("WIP", await Order("&sort=status"));
        Assert.Equal("PWI", await Order("&sort=status&dir=desc"));
        Assert.Equal("PIW", await Order("&sort=units"));
        Assert.Equal("WIP", await Order("&sort=units&dir=desc"));
        Assert.Equal("WIP", await Order("&sort=total"));
        Assert.Equal("PIW", await Order("&sort=total&dir=desc"));
        Assert.Equal("WIP", await Order("&sort=soldBy"));
        Assert.Equal("PIW", await Order("&sort=soldBy&dir=desc"));
    }
}
