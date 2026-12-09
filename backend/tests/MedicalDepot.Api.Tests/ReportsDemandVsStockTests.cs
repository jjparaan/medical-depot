using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Inquiries;

namespace MedicalDepot.Api.Tests;

public class ReportsDemandVsStockTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/reports/demand-vs-stock";

    [Fact]
    public async Task Lists_inquired_products_that_are_out_or_low_out_first_then_by_demand()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var out1 = await ReportsSupport.AddProductAsync(factory, "Out one", stock: 0, reorderLevel: 5);       // out
        var low2 = await ReportsSupport.AddProductAsync(factory, "Low two", stock: 3, reorderLevel: 5);       // low
        var edge = await ReportsSupport.AddProductAsync(factory, "Edge", stock: 5, reorderLevel: 5);          // low (== reorder level)
        var fine = await ReportsSupport.AddProductAsync(factory, "Fine", stock: 6, reorderLevel: 5);          // healthy: left out
        var negative = await ReportsSupport.AddProductAsync(factory, "Negative", stock: -2, reorderLevel: 0); // out
        var quiet = await ReportsSupport.AddProductAsync(factory, "Quiet", stock: 0, reorderLevel: 5);        // out but only inquired long ago
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (out1, 1), (negative, 10));
        for (var i = 0; i < 3; i++)
            await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (low2, 1));
        for (var i = 0; i < 2; i++)
            await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-2), InquiryStatus.Closed, (edge, 1));
        for (var i = 0; i < 5; i++)
            await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (fine, 1));
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-20), InquiryStatus.New, (quiet, 1));

        var week = await ReportsSupport.GetAsync<List<DemandVsStockRow>>(owner, $"{Url}?range=7");
        var month = await ReportsSupport.GetAsync<List<DemandVsStockRow>>(owner, $"{Url}?range=30");

        // Out of stock first (Negative has more units than Out one, so it leads), then low by inquiries.
        Assert.Equal(["Negative", "Out one", "Low two", "Edge"], week.Select(r => r.Name));
        Assert.Equal(
            [DemandStockStatus.Out, DemandStockStatus.Out, DemandStockStatus.Low, DemandStockStatus.Low],
            week.Select(r => r.Status));
        Assert.Equal((-2, 0, 1, 10), (week[0].StockOnHand, week[0].ReorderLevel, week[0].Inquiries, week[0].Units));
        Assert.Equal((3, 5, 3, 3), (week[2].StockOnHand, week[2].ReorderLevel, week[2].Inquiries, week[2].Units));
        Assert.Equal(out1.Sku, week[1].Sku);
        Assert.Equal(edge.Id, week[3].ProductId);
        // A longer range also reaches the product inquired about 20 days ago.
        Assert.Contains(month, r => r.Name == "Quiet" && r.Status == DemandStockStatus.Out);
    }

    [Fact]
    public async Task Only_the_first_50_rows_are_returned()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        for (var i = 0; i < 51; i++)
        {
            var product = await ReportsSupport.AddProductAsync(factory, $"Empty {i:00}", stock: 0);
            await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (product, 1));
        }

        var rows = await ReportsSupport.GetAsync<List<DemandVsStockRow>>(owner, $"{Url}?range=7");

        Assert.Equal(50, rows.Count);
        Assert.Equal("Empty 00", rows[0].Name);
    }

    [Fact]
    public async Task Nothing_out_or_low_gives_an_empty_list_and_a_bad_range_is_a_400()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var plenty = await ReportsSupport.AddProductAsync(factory, "Plenty", stock: 100, reorderLevel: 5);
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (plenty, 1));

        Assert.Empty(await ReportsSupport.GetAsync<List<DemandVsStockRow>>(owner, $"{Url}?range=7"));
        Assert.Contains("range", await ReportsSupport.BadRequestErrorsAsync(owner, $"{Url}?range=0"));
    }
}
