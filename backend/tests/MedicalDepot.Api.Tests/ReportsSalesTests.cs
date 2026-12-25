using System.Net;
using MedicalDepot.Application.Reports;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class ReportsSalesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/reports/sales";

    // The host's clock must stay near the real time (tokens are validated against it), so days are built from the real "now".
    private static readonly DateTimeOffset Now = ReportsSupport.Now();
    private static readonly DateOnly Today = PhilippineTime.DateOf(Now);
    private static readonly DateOnly Day = Today.AddDays(-3);

    private static DateTimeOffset PhMidnight(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), PhilippineTime.Offset).ToUniversalTime(); // Npgsql only writes UTC instants

    private static DateTimeOffset Noon(DateOnly day) => PhMidnight(day).AddHours(12);

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd");

    private static string Range(DateOnly from, DateOnly to) => $"{Url}?from={Iso(from)}&to={Iso(to)}";

    private sealed record Line(Product Product, int Quantity, decimal Price, decimal Cost, decimal VatRemoved = 0, decimal Discount = 0, string? Name = null);

    /// <summary>Every test starts with no sales or cash counts, so it sees only its own in the class's shared database (lines cascade).</summary>
    private Task ClearSalesAsync() => factory.WithDbAsync(async db =>
    {
        await db.Sales.ExecuteDeleteAsync();
        await db.CashCounts.ExecuteDeleteAsync();
    });

    private Task<Product> ProductAsync(string name = "Sold thing") => ReportsSupport.AddProductAsync(factory, name);

    private Task<Guid> AddSaleAsync(DateTimeOffset soldAt, params Line[] lines) => AddSaleAsync(soldAt, null, lines);

    /// <summary>Writes one walk-in sale sold at <paramref name="soldAt"/>; <paramref name="change"/> alters it before saving.</summary>
    private Task<Guid> AddSaleAsync(DateTimeOffset soldAt, Action<Sale>? change, params Line[] lines) =>
        factory.WithDbAsync(async db =>
        {
            var sale = new Sale { Source = SaleSource.WalkIn, SoldAt = soldAt, SoldBy = "test" };
            foreach (var line in lines)
                sale.Lines.Add(new SaleLine
                {
                    ProductId = line.Product.Id, ProductName = line.Name ?? line.Product.Name, Quantity = line.Quantity,
                    UnitPrice = line.Price, UnitCost = line.Cost, VatRemoved = line.VatRemoved, DiscountAmount = line.Discount,
                });
            change?.Invoke(sale);
            db.Sales.Add(sale);
            await db.SaveChangesAsync();
            return sale.Id;
        });

    private static void Void(Sale sale)
    {
        sale.Status = SaleStatus.Voided;
        sale.VoidedAt = sale.SoldAt;
        sale.VoidedBy = "test";
        sale.VoidReason = "test";
    }

    private static Action<Sale> Paid(PaymentMethod method, string? reference = null) => sale =>
    {
        sale.PaymentMethod = method;
        sale.PaymentReference = reference;
    };

    /// <summary>A count of coins only, compared with <paramref name="cashSales"/> and no starting cash, refunds or cash out.</summary>
    private Task AddCountAsync(DateOnly day, decimal coins, decimal cashSales) => factory.WithDbAsync(async db =>
    {
        db.CashCounts.Add(new CashCount { Date = day, Coins = coins, CashSales = cashSales, CountedBy = "test", CountedAt = Noon(day) });
        await db.SaveChangesAsync();
    });

    private static Action<Sale> Claim(DiscountType type, string name = "Claimant", string id = "ID-1") => sale =>
    {
        sale.DiscountType = type;
        sale.DiscountName = name;
        sale.DiscountIdNumber = id;
    };

    private async Task<(WebApplicationFactory<Program> Host, HttpClient Owner)> OwnerAsync()
    {
        var host = ReportsSupport.HostAt(factory, new MutableClock(Now));
        return (host, await ReportsSupport.SignInAsync(host));
    }

    private static Task<DailySalesDto> RangeAsync(HttpClient client, DateOnly from, DateOnly to) =>
        ReportsSupport.GetAsync<DailySalesDto>(client, Range(from, to));

    private static Task<SalesDayDto> DayAsync(HttpClient client, DateOnly day) =>
        ReportsSupport.GetAsync<SalesDayDto>(client, $"{Url}/{Iso(day)}");

    [Fact]
    public async Task Days_split_at_philippine_midnight()
    {
        await ClearSalesAsync();
        var product = await ProductAsync();
        // 15:59:59 and 16:00:00 UTC on Day are 23:59:59 on Day and 00:00:00 on the next in the Philippines.
        var utc = new DateTimeOffset(Day.ToDateTime(new TimeOnly(16, 0)), TimeSpan.Zero);
        var before = await AddSaleAsync(utc.AddSeconds(-1), new Line(product, 1, 10m, 4m));
        var after = await AddSaleAsync(utc, new Line(product, 1, 20m, 4m));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var range = await RangeAsync(owner, Day, Day.AddDays(1));
        var first = await DayAsync(owner, Day);
        var second = await DayAsync(owner, Day.AddDays(1));

        Assert.Equal([(Day.AddDays(1), 1, 20m), (Day, 1, 10m)], range.Days.Select(d => (d.Date, d.SalesCount, d.Revenue)));
        Assert.Equal(before, Assert.Single(first.Sales).Id);
        Assert.Equal(after, Assert.Single(second.Sales).Id);
    }

    [Fact]
    public async Task Every_day_of_the_range_is_listed_newest_first_with_a_total()
    {
        await ClearSalesAsync();
        var product = await ProductAsync();
        await AddSaleAsync(Noon(Day.AddDays(1)), new Line(product, 2, 20m, 10m));
        await AddSaleAsync(Noon(Day.AddDays(1)), new Line(product, 1, 60m, 40m));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var report = await RangeAsync(owner, Day, Day.AddDays(2));

        Assert.Equal((Day, Day.AddDays(2)), (report.From, report.To));
        Assert.Equal(
            [
                new DailySalesRow(Day.AddDays(2), 0, 0m, 0m, 0m, 0m, 0m, null),
                new DailySalesRow(Day.AddDays(1), 2, 100m, 0m, 0m, 60m, 40m, null),
                new DailySalesRow(Day, 0, 0m, 0m, 0m, 0m, 0m, null),
            ],
            report.Days);
        Assert.Equal(new SalesTotals(2, 100m, 0m, 0m, 60m, 40m), report.Total);
    }

    [Fact]
    public async Task A_voided_sale_is_listed_but_counted_nowhere()
    {
        await ClearSalesAsync();
        var kept = await ProductAsync("Kept");
        var voided = await ProductAsync("Voided only");
        await AddSaleAsync(Noon(Day), new Line(kept, 1, 10m, 4m));
        var voidedId = await AddSaleAsync(
            Noon(Day).AddMinutes(1), sale => { Claim(DiscountType.Senior)(sale); Void(sale); },
            new Line(voided, 1, 112m, 50m, 12m, 20m));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var range = await RangeAsync(owner, Day, Day);
        var day = await DayAsync(owner, Day);

        var expected = new SalesTotals(1, 10m, 0m, 0m, 4m, 6m);
        Assert.Equal(expected, range.Total);
        Assert.Equal(expected, day.Total);
        Assert.Equal(kept.Id, Assert.Single(day.Items).ProductId);
        Assert.All(day.Discounts, d => Assert.Equal((0, 0m, 0m), (d.SalesCount, d.VatRemoved, d.Discount)));
        Assert.Equal(2, day.Sales.Count);
        var row = day.Sales[1];
        Assert.Equal((voidedId, true, 80m), (row.Id, row.Voided, row.Total));
        Assert.False(day.Sales[0].Voided);
    }

    [Fact]
    public async Task Discounts_come_off_revenue_and_are_summed_by_type()
    {
        await ClearSalesAsync();
        var product = await ProductAsync();
        await AddSaleAsync(Noon(Day), Claim(DiscountType.Senior), new Line(product, 1, 112m, 50m, 12m, 20m));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var one = await DayAsync(owner, Day);

        Assert.Equal(new SalesTotals(1, 80m, 12m, 20m, 50m, 30m), one.Total);
        Assert.Equal([new DayDiscountRow("Senior", 1, 12m, 20m), new DayDiscountRow("Pwd", 0, 0m, 0m)], one.Discounts);
        var sale = Assert.Single(one.Sales);
        Assert.Equal(("Senior", "WalkIn", 80m, "test"), (sale.DiscountType, sale.Source, sale.Total, sale.SoldBy));
        Assert.Equal(Noon(Day), sale.SoldAt);

        await AddSaleAsync(Noon(Day), Claim(DiscountType.Pwd), new Line(product, 1, 56m, 25m, 6m, 10m));
        await AddSaleAsync(Noon(Day), Claim(DiscountType.Pwd), new Line(product, 1, 56m, 25m, 6m, 10m));
        var three = await DayAsync(owner, Day);

        Assert.Equal([new DayDiscountRow("Senior", 1, 12m, 20m), new DayDiscountRow("Pwd", 2, 12m, 20m)], three.Discounts);
    }

    [Fact]
    public async Task Todays_figures_match_the_dashboard_summary()
    {
        await ClearSalesAsync();
        var product = await ProductAsync();
        await AddSaleAsync(PhMidnight(Today), new Line(product, 3, 12.50m, 7.25m));
        await AddSaleAsync(PhMidnight(Today), Claim(DiscountType.Senior), new Line(product, 1, 112m, 50m, 12m, 20m));
        await AddSaleAsync(PhMidnight(Today), Void, new Line(product, 1, 99m, 50m));
        await AddSaleAsync(PhMidnight(Today).AddSeconds(-1), new Line(product, 1, 99m, 50m));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var summary = await ReportsSupport.GetAsync<SalesSummaryDto>(owner, "/api/admin/sales/summary?period=today");
        var day = await DayAsync(owner, Today);

        Assert.Equal(
            (summary.Revenue, summary.Cost, summary.Profit, summary.SalesCount),
            (day.Total.Revenue, day.Total.Cost, day.Total.Profit, day.Total.SalesCount));
        Assert.Equal((117.50m, 71.75m, 2), (day.Total.Revenue, day.Total.Cost, day.Total.SalesCount));
    }

    [Fact]
    public async Task Items_are_grouped_by_product_highest_revenue_first_with_the_latest_name()
    {
        await ClearSalesAsync();
        var small = await ProductAsync("Small");
        var big = await ProductAsync("Big");
        await AddSaleAsync(Noon(Day).AddHours(1), new Line(big, 2, 50m, 30m, Name: "New name"));
        await AddSaleAsync(Noon(Day), new Line(big, 1, 50m, 30m, Name: "Old name"), new Line(small, 1, 20m, 5m, Name: "Small"));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var day = await DayAsync(owner, Day);

        Assert.Equal(
            [new DayItemRow(big.Id, "New name", 3, 150m, 90m, 60m), new DayItemRow(small.Id, "Small", 1, 20m, 5m, 15m)],
            day.Items);
    }

    [Fact]
    public async Task A_sale_from_an_inquiry_shows_the_inquirys_customer_name()
    {
        await ClearSalesAsync();
        var product = await ProductAsync();
        var inquiry = new Inquiry
        {
            CustomerName = "Inquiry Person", Phone = "09171234567", Status = InquiryStatus.Closed, CreatedAt = Noon(Day),
        };
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });
        await AddSaleAsync(Noon(Day), s => { s.Source = SaleSource.Inquiry; s.InquiryId = inquiry.Id; }, new Line(product, 1, 10m, 4m));
        await AddSaleAsync(Noon(Day).AddMinutes(1), s => s.CustomerName = "Counter Person", new Line(product, 1, 10m, 4m));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var day = await DayAsync(owner, Day);

        Assert.Equal([("Inquiry Person", "Inquiry"), ("Counter Person", "WalkIn")], day.Sales.Select(s => (s.CustomerName!, s.Source)));
    }

    [Fact]
    public async Task Payments_are_summed_per_method_in_a_fixed_order_leaving_out_voided_sales()
    {
        await ClearSalesAsync();
        var product = await ProductAsync();
        await AddSaleAsync(Noon(Day), new Line(product, 1, 1m, 0m)); // no method recorded
        await AddSaleAsync(Noon(Day), Paid(PaymentMethod.Other), new Line(product, 1, 2m, 0m));
        await AddSaleAsync(Noon(Day), Paid(PaymentMethod.BankTransfer), new Line(product, 1, 3m, 0m));
        await AddSaleAsync(Noon(Day), Paid(PaymentMethod.Maya), new Line(product, 1, 4m, 0m));
        await AddSaleAsync(Noon(Day), Paid(PaymentMethod.GCash), new Line(product, 1, 5m, 0m));
        await AddSaleAsync(Noon(Day), Paid(PaymentMethod.Cash), new Line(product, 1, 112m, 0m, 12m, 20m));
        await AddSaleAsync(Noon(Day), sale => { Paid(PaymentMethod.Card)(sale); Void(sale); }, new Line(product, 1, 99m, 0m));
        await AddSaleAsync(Noon(Day), sale => { Paid(PaymentMethod.Cash)(sale); Void(sale); }, new Line(product, 1, 99m, 0m));
        await AddSaleAsync(Noon(Day.AddDays(1)), Paid(PaymentMethod.Cash), new Line(product, 2, 10m, 0m));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var one = await DayAsync(owner, Day);
        var range = await RangeAsync(owner, Day, Day.AddDays(1));

        PaymentRow[] others =
        [
            new("GCash", 1, 5m), new("Maya", 1, 4m), new("BankTransfer", 1, 3m), new("Other", 1, 2m), new(null, 1, 1m),
        ];
        Assert.Equal([new PaymentRow("Cash", 1, 80m), .. others], one.Payments);
        Assert.Equal([new PaymentRow("Cash", 2, 100m), .. others], range.Payments);
        Assert.Equal(one.Total.Revenue, one.Payments.Sum(p => p.Total));
        Assert.Equal(range.Total.Revenue, range.Payments.Sum(p => p.Total));
    }

    [Fact]
    public async Task Each_day_carries_its_cash_count_as_it_stands()
    {
        await ClearSalesAsync();
        var product = await ProductAsync();
        foreach (var (day, price) in new[] { (Day, 100m), (Day.AddDays(1), 50m), (Day.AddDays(2), 50m), (Today, 10m) })
            await AddSaleAsync(Noon(day), Paid(PaymentMethod.Cash), new Line(product, 1, price, 0m));
        await AddCountAsync(Day, coins: 80m, cashSales: 100m); // short
        await AddCountAsync(Day.AddDays(1), coins: 50m, cashSales: 50m); // matches
        await AddCountAsync(Day.AddDays(2), coins: 30m, cashSales: 30m); // matched, then 20.00 more was sold for cash
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var range = await RangeAsync(owner, Day, Today);
        var changed = await DayAsync(owner, Day.AddDays(2));
        var uncounted = await DayAsync(owner, Today);

        Assert.Equal(
            [null, new DayCashDto(0m, -20m, true), new DayCashDto(0m, 0m, false), new DayCashDto(-20m, -20m, false)],
            range.Days.Select(d => d.Cash));
        var count = changed.CashCount!;
        Assert.Equal((Day.AddDays(2), 30m, 30m, 0m, -20m, true),
            (count.Date, count.Counted, count.CashSales, count.Difference, count.DifferenceNow, count.SalesChanged));
        Assert.Null(uncounted.CashCount);
    }

    [Fact]
    public async Task A_day_counted_without_sales_still_shows_its_count()
    {
        await ClearSalesAsync();
        await AddCountAsync(Day, coins: 5m, cashSales: 0m);
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var range = await RangeAsync(owner, Day, Day);
        var one = await DayAsync(owner, Day);

        Assert.Equal(new DayCashDto(5m, 5m, false), Assert.Single(range.Days).Cash);
        Assert.Empty(range.Payments);
        Assert.Empty(one.Payments);
        Assert.Equal((5m, 5m, false), (one.CashCount!.Difference, one.CashCount.DifferenceNow, one.CashCount.SalesChanged));
    }

    [Fact]
    public async Task The_days_sales_carry_how_they_were_paid()
    {
        await ClearSalesAsync();
        var product = await ProductAsync();
        await AddSaleAsync(Noon(Day), Paid(PaymentMethod.BankTransfer, "REF-1"), new Line(product, 1, 10m, 4m));
        await AddSaleAsync(Noon(Day).AddMinutes(1), sale => { Paid(PaymentMethod.GCash, "REF-2")(sale); Void(sale); },
            new Line(product, 1, 10m, 4m));
        await AddSaleAsync(Noon(Day).AddMinutes(2), new Line(product, 1, 10m, 4m));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var day = await DayAsync(owner, Day);

        Assert.Equal(
            [("BankTransfer", "REF-1"), ("GCash", "REF-2"), (null, null)],
            day.Sales.Select(s => (s.PaymentMethod, s.PaymentReference)));
    }

    public static TheoryData<string, string> BadRequests => new()
    {
        { $"{Url}?to={Iso(Day)}", "from" },
        { $"{Url}?from={Iso(Day)}&to=soon", "to" },
        { Range(Day, Day.AddDays(-1)), "from" },
        { Range(Day, Today.AddDays(1)), "to" },
        { Range(Today.AddDays(-92), Today), "from" },
        { Range(DateOnly.MinValue, DateOnly.MinValue), "from" },
        { $"{Url}/2026-13-01", "day" },
        { $"{Url}/{Iso(Today.AddDays(1))}", "day" },
        { $"{Url}/0001-01-01", "day" },
    };

    [Theory]
    [MemberData(nameof(BadRequests))]
    public async Task A_bad_date_or_range_is_a_400_keyed_by_the_field(string url, string field)
    {
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var errors = await ReportsSupport.BadRequestErrorsAsync(owner, url);

        Assert.Contains(field, errors.Keys);
    }

    [Fact]
    public async Task A_range_of_92_days_is_allowed()
    {
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var report = await RangeAsync(owner, Today.AddDays(-91), Today);

        Assert.Equal(92, report.Days.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Both_the_reports_and_the_sales_permissions_are_needed(bool dayRoute)
    {
        var url = dayRoute ? $"{Url}/{Iso(Today)}" : Range(Today, Today);
        var salesOnly = await factory.CreateCustomRoleAsync(null, Permissions.Sales);

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Investor)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(salesOnly)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await factory.ClientAsync(Roles.Owner)).GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task The_day_never_carries_the_claimants_name_or_id_number()
    {
        await ClearSalesAsync();
        var product = await ProductAsync();
        await AddSaleAsync(Noon(Day), Claim(DiscountType.Pwd, "Secret Claimant", "PWD-998877"), new Line(product, 1, 112m, 50m, 12m, 20m));
        var (host, owner) = await OwnerAsync();
        using var scope = host;

        var response = await owner.GetAsync($"{Url}/{Iso(Day)}");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("Secret Claimant", text);
        Assert.DoesNotContain("PWD-998877", text);
    }
}
