using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Reports;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class SalesSummaryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/sales/summary";

    private static readonly DateTimeOffset Instant = ReportsSupport.Now().AddMinutes(-5);

    /// <summary>Every test starts with no sales, so it sees only its own in the class's shared database (lines cascade).</summary>
    private Task ClearSalesAsync() => factory.WithDbAsync(db => db.Sales.ExecuteDeleteAsync());

    /// <summary>Writes one sale on its own inquiry, sold at <paramref name="soldAt"/>, with one line per (quantity, price, cost).</summary>
    private async Task<Guid> AddSaleAsync(
        DateTimeOffset soldAt, SaleStatus status = SaleStatus.Completed, params (int Quantity, decimal Price, decimal Cost)[] lines)
    {
        var product = await ReportsSupport.AddProductAsync(factory, "Sold thing");
        return await factory.WithDbAsync(async db =>
        {
            var inquiry = new Inquiry
            {
                CustomerName = "Customer",
                Phone = "0917" + Random.Shared.Next(1_000_000, 9_999_999),
                Status = InquiryStatus.Closed,
                CreatedAt = soldAt,
            };
            var sale = new Sale { InquiryId = inquiry.Id, Status = status, SoldAt = soldAt, SoldBy = "test" };
            if (status == SaleStatus.Voided)
            {
                sale.VoidedAt = soldAt;
                sale.VoidedBy = "test";
                sale.VoidReason = "test";
            }
            foreach (var (quantity, price, cost) in lines)
                sale.Lines.Add(new SaleLine
                {
                    ProductId = product.Id, ProductName = product.Name, Quantity = quantity, UnitPrice = price, UnitCost = cost,
                });
            db.Inquiries.Add(inquiry);
            db.Sales.Add(sale);
            await db.SaveChangesAsync();
            return sale.Id;
        });
    }

    private async Task<(WebApplicationFactory<Program> Host, HttpClient Owner)> OwnerAtAsync(DateTimeOffset now)
    {
        var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        return (host, await ReportsSupport.SignInAsync(host));
    }

    [Fact]
    public async Task Revenue_cost_profit_and_margin_come_from_the_frozen_lines()
    {
        await ClearSalesAsync();
        // Sale one: 2 x 20.00 (cost 10.00) = 40.00 / 20.00. Sale two: 1 x 60.00 (cost 40.00) = 60.00 / 40.00.
        await AddSaleAsync(Instant, SaleStatus.Completed, (2, 20.00m, 10.00m));
        await AddSaleAsync(Instant, SaleStatus.Completed, (1, 60.00m, 40.00m));
        var (host, owner) = await OwnerAtAsync(ReportsSupport.Now());
        using var scope = host;

        var summary = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, $"{Url}?period=all");

        Assert.Equal(100.00m, summary.Revenue);
        Assert.Equal(60.00m, summary.Cost);
        Assert.Equal(40.00m, summary.Profit);
        Assert.Equal(0.4m, summary.Margin);
        Assert.Equal(2, summary.SalesCount);
    }

    [Fact]
    public async Task Voided_sales_are_excluded()
    {
        await ClearSalesAsync();
        await AddSaleAsync(Instant, SaleStatus.Voided, (2, 20.00m, 10.00m));
        var (host, owner) = await OwnerAtAsync(ReportsSupport.Now());
        using var scope = host;

        var summary = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, $"{Url}?period=all");

        Assert.Equal((0m, 0m, 0m, 0), (summary.Revenue, summary.Cost, summary.Profit, summary.SalesCount));
        Assert.Null(summary.Margin);
    }

    [Fact]
    public async Task No_sales_gives_zero_and_a_null_margin()
    {
        await ClearSalesAsync();
        var (host, owner) = await OwnerAtAsync(ReportsSupport.Now());
        using var scope = host;

        var summary = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, Url);

        Assert.Equal((0m, 0m, 0m, 0), (summary.Revenue, summary.Cost, summary.Profit, summary.SalesCount));
        Assert.Null(summary.Margin);
    }

    // The host's clock must stay near the real time (tokens are validated against it), so the boundaries below are built
    // from the real "now": Philippine midnight of a day, and the second before it.
    private static DateTimeOffset PhMidnight(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), PhilippineTime.Offset).ToUniversalTime(); // Npgsql only writes UTC instants

    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    /// <summary>Sells at <paramref name="start"/> (inside the period) and one second earlier (outside it); only the first counts.</summary>
    private async Task AssertPeriodStartsAtAsync(string period, DateTimeOffset start, int allCount = 2)
    {
        await ClearSalesAsync();
        await AddSaleAsync(start, SaleStatus.Completed, (1, 10.00m, 4.00m));
        await AddSaleAsync(start - OneSecond, SaleStatus.Completed, (1, 10.00m, 4.00m));
        var (host, owner) = await OwnerAtAsync(ReportsSupport.Now());
        using var scope = host;

        var inPeriod = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, $"{Url}?period={period}");
        var all = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, $"{Url}?period=all");

        Assert.Equal(period, inPeriod.Period);
        Assert.Equal(start, inPeriod.From);
        Assert.Equal(1, inPeriod.SalesCount);
        Assert.Equal(10.00m, inPeriod.Revenue);
        Assert.Null(all.From);
        Assert.Equal(allCount, all.SalesCount);
    }

    [Fact]
    public Task Today_starts_at_philippine_midnight() =>
        AssertPeriodStartsAtAsync("today", PhMidnight(PhilippineTime.DateOf(ReportsSupport.Now())));

    [Fact]
    public Task Seven_days_start_six_days_before_today_at_philippine_midnight() =>
        AssertPeriodStartsAtAsync("7d", PhMidnight(PhilippineTime.DateOf(ReportsSupport.Now()).AddDays(-6)));

    [Fact]
    public Task Month_starts_on_the_first_at_philippine_midnight()
    {
        var today = PhilippineTime.DateOf(ReportsSupport.Now());
        return AssertPeriodStartsAtAsync("month", PhMidnight(new DateOnly(today.Year, today.Month, 1)));
    }

    [Fact]
    public async Task All_time_includes_old_sales_and_has_no_start()
    {
        await ClearSalesAsync();
        await AddSaleAsync(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), SaleStatus.Completed, (1, 10.00m, 4.00m));
        var (host, owner) = await OwnerAtAsync(ReportsSupport.Now());
        using var scope = host;

        var all = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, $"{Url}?period=all");
        var month = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, $"{Url}?period=month");

        Assert.Equal(("all", null), (all.Period, all.From));
        Assert.Equal(1, all.SalesCount);
        Assert.Equal(0, month.SalesCount);
    }

    [Fact]
    public async Task Default_period_is_month_and_a_bad_period_is_a_400_keyed_period()
    {
        await ClearSalesAsync();
        var now = ReportsSupport.Now();
        var (host, owner) = await OwnerAtAsync(now);
        using var scope = host;

        var summary = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, Url);
        var errors = await ReportsSupport.BadRequestErrorsAsync(owner, $"{Url}?period=week");

        var today = PhilippineTime.DateOf(now);
        Assert.Equal("month", summary.Period);
        Assert.Equal(PhMidnight(new DateOnly(today.Year, today.Month, 1)), summary.From);
        Assert.Contains("period", errors.Keys);
    }

    [Fact]
    public async Task Only_holders_of_sales_may_read_it()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Staff)).GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Investor)).GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await factory.ClientAsync(Roles.Owner)).GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task Editing_the_product_cost_later_does_not_change_past_profit()
    {
        await ClearSalesAsync();
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 5, Price: 5.50m, Cost: 3.25m));
        var line = lines[0];
        var host = ReportsSupport.HostAt(factory, new MutableClock(ReportsSupport.Now()));
        using var scope = host;
        var owner = await ReportsSupport.SignInAsync(host);
        var sold = await owner.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
            new RecordSaleRequest([new SaleLineRequest(line.ItemId, 2, 6.00m)], PaymentMethod: "Cash"));
        Assert.Equal(HttpStatusCode.Created, sold.StatusCode);

        var edit = await owner.PutJsonAsync($"/api/admin/products/{line.Product.Id}",
            TestData.Product(line.Product.CategoryId, line.Product.Sku) with { Price = 99m, CostPrice = 50m });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);

        var summary = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, $"{Url}?period=all");
        Assert.Equal(12.00m, summary.Revenue);
        Assert.Equal(6.50m, summary.Cost);
        Assert.Equal(5.50m, summary.Profit);
        Assert.Equal(1, summary.SalesCount);
    }
}
