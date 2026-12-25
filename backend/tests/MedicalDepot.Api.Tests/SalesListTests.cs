using System.Net;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>The sales list, one sale by id and the product options of the New sale form.</summary>
public class SalesListTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = WalkInSupport.Url;

    private static Task<PagedResult<SaleSummaryDto>> ListAsync(HttpClient client, string query = "") =>
        ReportsSupport.GetAsync<PagedResult<SaleSummaryDto>>(client, $"{Url}{query}");

    /// <summary>A sale from an inquiry of Maria Santos (today).</summary>
    private async Task<SaleDto> InquirySaleAsync(HttpClient staff)
    {
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 5));
        var response = await staff.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 2, 5.50m)], PaymentMethod: "Cash"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<SaleDto>();
    }

    private Task MoveAsync(Guid saleId, DateTimeOffset soldAt) =>
        factory.WithDbAsync(db => db.Sales.Where(s => s.Id == saleId).ExecuteUpdateAsync(s => s.SetProperty(x => x.SoldAt, soldAt)));

    [Fact]
    public async Task The_list_has_both_kinds_newest_first_with_filters_search_and_paging()
    {
        await factory.WithDbAsync(db => db.Sales.ExecuteDeleteAsync());
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 50);
        var other = await WalkInSupport.ProductAsync(factory, staff, stock: 50);
        var inquiry = await InquirySaleAsync(staff);
        var phone = await WalkInSupport.RecordAsync(staff, WalkInSupport.Sale("Phone", "Santos Clinic", (product.Id, 2, 5m), (other.Id, 1, 2.50m)));
        var walkIn = await WalkInSupport.RecordAsync(staff, WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 5m)));
        (await owner.PostJsonAsync($"{Url}/{phone.Id}/void", new VoidSaleRequest("Mistake"))).EnsureSuccessStatusCode();

        Assert.Equal((inquiry.InquiryId, SaleSource.Inquiry, "Maria Santos"), (inquiry.InquiryId!.Value, inquiry.Source, inquiry.CustomerName));

        var all = await ListAsync(staff);
        Assert.Equal((3, 1, 20), (all.Total, all.Page, all.PageSize));
        Assert.Equal([walkIn.Id, phone.Id, inquiry.Id], all.Items.Select(i => i.Id));
        var row = all.Items[1];
        Assert.Equal((SaleSource.Phone, SaleStatus.Voided, "Santos Clinic", null, 12.50m, 3, phone.SoldBy),
            (row.Source, row.Status, row.CustomerName, row.InquiryId, row.Total, row.Units, row.SoldBy));
        Assert.Equal((SaleSource.Inquiry, "Maria Santos", inquiry.InquiryId, 11.00m, 2),
            (all.Items[2].Source, all.Items[2].CustomerName, all.Items[2].InquiryId, all.Items[2].Total, all.Items[2].Units));
        Assert.Null(all.Items[0].CustomerName);

        Assert.Equal([phone.Id, inquiry.Id], (await ListAsync(staff, "?search=%20SANTOS%20")).Items.Select(i => i.Id));
        Assert.Equal([phone.Id], (await ListAsync(staff, "?search=clinic")).Items.Select(i => i.Id));
        Assert.Equal([inquiry.Id], (await ListAsync(staff, "?source=Inquiry")).Items.Select(i => i.Id));
        Assert.Equal([walkIn.Id], (await ListAsync(staff, "?source=WalkIn")).Items.Select(i => i.Id));
        var second = await ListAsync(staff, "?page=2&pageSize=1");
        Assert.Equal((3, phone.Id), (second.Total, Assert.Single(second.Items).Id));
        Assert.Equal(["source"], (await ReportsSupport.BadRequestErrorsAsync(staff, $"{Url}?source=Shop")).Keys);
    }

    [Fact]
    public async Task Without_the_sales_module_only_todays_sales_are_visible()
    {
        await factory.WithDbAsync(db => db.Sales.ExecuteDeleteAsync());
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 50);
        var today = await WalkInSupport.RecordAsync(staff, WalkInSupport.Sale("WalkIn", "Today", (product.Id, 1, 5m)));
        var yesterday = await WalkInSupport.RecordAsync(staff, WalkInSupport.Sale("WalkIn", "Yesterday", (product.Id, 1, 5m)));
        var older = await WalkInSupport.RecordAsync(staff, WalkInSupport.Sale("WalkIn", "Older", (product.Id, 1, 5m)));
        // The Philippine day started at this instant; one second before it is yesterday.
        var midnight = SalesPeriodRules.From(SalesPeriod.Today, DateTimeOffset.UtcNow)!.Value;
        await MoveAsync(today.Id, midnight);
        await MoveAsync(yesterday.Id, midnight.AddSeconds(-1));
        await MoveAsync(older.Id, midnight.AddDays(-60));

        // Whatever period staff ask for (even a bad one), it is today.
        foreach (var query in new[] { "", "?period=all", "?period=7d", "?period=nonsense" })
            Assert.Equal([today.Id], (await ListAsync(staff, query)).Items.Select(i => i.Id));
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"{Url}/{today.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync($"{Url}/{yesterday.Id}")).StatusCode);

        Assert.Equal([today.Id], (await ListAsync(owner)).Items.Select(i => i.Id)); // the default is today for everyone
        Assert.Equal([today.Id, yesterday.Id], (await ListAsync(owner, "?period=7d")).Items.Select(i => i.Id));
        Assert.Equal([today.Id, yesterday.Id, older.Id], (await ListAsync(owner, "?period=all")).Items.Select(i => i.Id));
        Assert.Equal(["period"], (await ReportsSupport.BadRequestErrorsAsync(owner, $"{Url}?period=nonsense")).Keys);
        Assert.Equal("Older", (await ReportsSupport.GetAsync<SaleDto>(owner, $"{Url}/{older.Id}")).CustomerName);
    }

    [Fact]
    public async Task A_sale_can_be_read_by_id_and_an_unknown_one_is_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiry = await InquirySaleAsync(staff);

        var read = await ReportsSupport.GetAsync<SaleDto>(staff, $"{Url}/{inquiry.Id}");

        Assert.Equal((inquiry.Id, inquiry.InquiryId, "Maria Santos", 11.00m), (read.Id, read.InquiryId, read.CustomerName, read.Total));
        Assert.Equal(inquiry.Lines, read.Lines);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync($"{Url}/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Product_options_show_what_can_be_sold_now_without_cost()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var key = Guid.NewGuid().ToString("N")[..10];
        var plain = await WalkInSupport.ProductAsync(factory, staff, stock: 7, price: 12m, published: false, name: $"B {key}");
        var empty = await WalkInSupport.ProductAsync(factory, staff, stock: 0, name: $"C {key}");
        var category = await TestData.CreateCategoryAsync(staff);
        var tracked = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"A {key}", TracksExpiry = true });
        await BatchSupport.ReceiveAsync(staff, tracked.Id, 4, "OLD", BatchSupport.Today.AddDays(5));
        await BatchSupport.ReceiveAsync(staff, tracked.Id, 2, "ONE", BatchSupport.Today.AddDays(50));
        await BatchSupport.ReceiveAsync(staff, tracked.Id, 3, "TWO", BatchSupport.Today);
        var old = (await BatchSupport.BatchesAsync(staff, tracked.Id)).Single(b => b.LotNumber == "OLD");
        await BatchSupport.SetExpiryAsync(staff, tracked.Id, old, BatchSupport.Today.AddDays(-1));
        var recorder = await factory.ClientAsync(await factory.CreateCustomRoleAsync(null, "record_sales"));

        var response = await recorder.GetAsync($"{Url}/product-options?search={key.ToUpperInvariant()}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("cost", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            [
                new SaleProductOptionDto(tracked.Id, $"A {key}", tracked.Sku, 5.50m, 5, true),
                new SaleProductOptionDto(plain.Id, $"B {key}", plain.Sku, 12m, 7, true),
                new SaleProductOptionDto(empty.Id, $"C {key}", empty.Sku, 5.50m, 0, true),
            ],
            await response.ReadAsAsync<List<SaleProductOptionDto>>());

        var bySku = await ReportsSupport.GetAsync<List<SaleProductOptionDto>>(recorder, $"{Url}/product-options?search={plain.Sku}");
        Assert.Equal(plain.Id, Assert.Single(bySku).Id);
    }

    [Fact]
    public async Task Product_options_return_at_most_twenty()
    {
        await factory.WithDbAsync(async db =>
        {
            var category = new Domain.Catalog.Category { Name = $"Many {Guid.NewGuid():N}", Slug = $"many-{Guid.NewGuid():N}" };
            db.Categories.Add(category);
            for (var i = 0; i < 21; i++)
                db.Products.Add(new Domain.Catalog.Product
                {
                    Name = $"Bulk {i:00}", Slug = $"bulk-{Guid.NewGuid():N}", Sku = TestData.NewSku(), CategoryId = category.Id, Price = 1m, CostPrice = 1m,
                });
            await db.SaveChangesAsync();
        });
        var staff = await factory.ClientAsync(Roles.Staff);

        var options = await ReportsSupport.GetAsync<List<SaleProductOptionDto>>(staff, $"{Url}/product-options?search=Bulk");

        Assert.Equal(Enumerable.Range(0, 20).Select(i => $"Bulk {i:00}"), options.Select(o => o.Name));
    }

    [Fact]
    public async Task Walk_in_sales_count_in_the_revenue_summary()
    {
        await factory.WithDbAsync(db => db.Sales.ExecuteDeleteAsync());
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await WalkInSupport.ProductAsync(factory, owner, stock: 5);
        await WalkInSupport.RecordAsync(owner, WalkInSupport.Sale("WalkIn", null, (product.Id, 2, 10m)));

        var summary = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, $"{Url}/summary?period=today");

        Assert.Equal((20m, 6.50m, 1), (summary.Revenue, summary.Cost, summary.SalesCount));
    }
}
