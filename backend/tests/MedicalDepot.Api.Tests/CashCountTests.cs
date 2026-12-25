using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Reports;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Sales;
using MedicalDepot.Domain.Settings;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>The end-of-day count of the cash drawer and the earlier counts.</summary>
public class CashCountTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/cash-counts";
    private const string TodayUrl = Url + "/today";
    private const string AlreadyCounted = "Someone already counted today. Check their count first.";
    private const string DayChanged = "The day has changed. Count today's cash.";
    private const string BadAmount = "Enter an amount of 0 or more, with at most two decimals.";
    private const string BadQuantity = "Enter a whole number from 0 to 9,999.";

    // The host's clock must stay near the real time (tokens are validated against it), so days are built from the real "now".
    private static readonly DateTimeOffset Now = ReportsSupport.Now();
    private static readonly DateOnly Today = PhilippineTime.DateOf(Now);

    private static DateTimeOffset PhMidnight(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), PhilippineTime.Offset).ToUniversalTime(); // Npgsql only writes UTC instants

    private static DateTimeOffset Noon(DateOnly day) => PhMidnight(day).AddHours(12);

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd");

    private static CashCountRequest Count(
        int? replaces = null, int b1000 = 0, int b500 = 0, int b200 = 0, int b100 = 0, int b50 = 0, int b20 = 0,
        decimal coins = 0, decimal? starting = 0, decimal cashOut = 0, string? reason = null, DateOnly? date = null) =>
        new(date ?? Today, replaces, b1000, b500, b200, b100, b50, b20, coins, starting, cashOut, reason);

    /// <summary>A host at <see cref="Now"/> with no sales, counts or cash audit entries, and the seeded owner signed in.</summary>
    private async Task<(WebApplicationFactory<Program> Host, HttpClient Owner)> StartAsync()
    {
        await factory.WithDbAsync(async db =>
        {
            await db.Sales.ExecuteDeleteAsync();
            await db.CashCounts.ExecuteDeleteAsync();
            await db.AuditEntries.Where(a => a.Action.StartsWith("cash.")).ExecuteDeleteAsync();
        });
        var host = ReportsSupport.HostAt(factory, new MutableClock(Now));
        return (host, await ReportsSupport.SignInAsync(host));
    }

    private static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> host, string username)
    {
        var client = host.CreateClient();
        var response = await client.PostJsonAsync("/api/auth/login", new { username, password = ApiFactory.Password });
        response.EnsureSuccessStatusCode();
        var login = await response.ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    private Task<Product> ProductAsync() => ReportsSupport.AddProductAsync(factory, "Sold thing " + Guid.NewGuid().ToString("N")[..8]);

    /// <summary>Writes a one-unit walk-in sale straight to the database.</summary>
    private Task AddSaleAsync(
        Product product, DateTimeOffset soldAt, decimal price, PaymentMethod? method = PaymentMethod.Cash,
        DateTimeOffset? voidedAt = null, decimal vatRemoved = 0, decimal discount = 0) =>
        factory.WithDbAsync(async db =>
        {
            var sale = new Sale { Source = SaleSource.WalkIn, SoldAt = soldAt, SoldBy = "test", PaymentMethod = method };
            sale.Lines.Add(new SaleLine
            {
                ProductId = product.Id, ProductName = product.Name, Quantity = 1, UnitPrice = price, UnitCost = 1m,
                VatRemoved = vatRemoved, DiscountAmount = discount,
            });
            if (voidedAt is not null)
            {
                sale.Status = SaleStatus.Voided;
                sale.VoidedAt = voidedAt;
                sale.VoidedBy = "test";
                sale.VoidReason = "test";
            }
            db.Sales.Add(sale);
            await db.SaveChangesAsync();
        });

    private static async Task<CashCountDto> SaveAsync(HttpClient client, CashCountRequest request)
    {
        var response = await client.PutJsonAsync(TodayUrl, request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsAsync<CashCountDto>();
    }

    private static Task<TodaysCashCountDto> TodayAsync(HttpClient client) =>
        ReportsSupport.GetAsync<TodaysCashCountDto>(client, TodayUrl);

    private Task<int> RowsAsync() => factory.WithDbAsync(db => db.CashCounts.CountAsync());

    [Fact]
    public async Task Before_a_count_the_expected_amount_is_not_sent()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;
        await AddSaleAsync(await ProductAsync(), PhMidnight(Today), 500m);
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        await using var restore = await SettingsApi.OverrideAsync(superAdmin, SettingNames.CashCountStartingCash, "1500.50");
        // The setting was changed on the factory's own host; a fresh one reads it from the database.
        using var fresh = ReportsSupport.HostAt(factory, new MutableClock(Now));
        var client = await ReportsSupport.SignInAsync(fresh);

        var response = await client.GetAsync(TodayUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(text);
        Assert.Equal(["count", "date", "defaultStartingCash"], json.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("count").ValueKind);
        Assert.DoesNotContain("expected", text);
        Assert.DoesNotContain("cashSales", text);
        Assert.DoesNotContain("refunds", text);
        var today = await TodayAsync(client);
        Assert.Equal((Today, 1500.50m), (today.Date, today.DefaultStartingCash));
    }

    [Fact]
    public async Task Cash_sales_and_refunds_follow_the_day_they_happened()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;
        var product = await ProductAsync();
        var morning = PhMidnight(Today).AddHours(1);
        await AddSaleAsync(product, morning, 500m);
        await AddSaleAsync(product, morning, 300m, voidedAt: morning.AddMinutes(1));
        await AddSaleAsync(product, Noon(Today.AddDays(-1)), 200m, voidedAt: morning);
        await AddSaleAsync(product, morning, 999m, PaymentMethod.GCash);
        await AddSaleAsync(product, morning, 111m, method: null);

        var saved = await SaveAsync(owner, Count(starting: 1000m, cashOut: 50m, reason: "  Delivery fee  "));

        Assert.Equal((800m, 500m, 1250m), (saved.CashSales, saved.Refunds, saved.Expected));
        Assert.Equal((0m, -1250m, -1250m), (saved.Counted, saved.Difference, saved.DifferenceNow));
        Assert.Equal(("Delivery fee", 1, false), (saved.CashOutReason, saved.Attempt, saved.SalesChanged));
        Assert.Equal(Today, saved.Date);
        Assert.Equal(Now, saved.CountedAt);
        Assert.NotEmpty(saved.CountedBy);
        Assert.Equal(saved, (await TodayAsync(owner)).Count);
    }

    [Fact]
    public async Task A_discounted_cash_sale_counts_what_was_charged_and_days_split_at_philippine_midnight()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;
        var product = await ProductAsync();
        await AddSaleAsync(product, PhMidnight(Today), 112m, vatRemoved: 12m, discount: 20m);
        await AddSaleAsync(product, PhMidnight(Today).AddSeconds(-60), 999m);

        var saved = await SaveAsync(owner, Count());

        Assert.Equal((80m, 0m), (saved.CashSales, saved.Refunds));
    }

    [Fact]
    public async Task Bills_and_coins_add_up_and_an_empty_drawer_is_a_count()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;

        var empty = await SaveAsync(owner, Count());

        Assert.Equal((0m, 0m, 0m), (empty.Counted, empty.Expected, empty.Difference));

        var full = await SaveAsync(owner, Count(replaces: 1, b1000: 1, b500: 2, b200: 3, b100: 4, b50: 5, b20: 6, coins: 7.25m));

        Assert.Equal(1000m + 1000m + 600m + 400m + 250m + 120m + 7.25m, full.Counted);
        Assert.Equal((1, 2, 3, 4, 5, 6, 7.25m),
            (full.Bills1000, full.Bills500, full.Bills200, full.Bills100, full.Bills50, full.Bills20, full.Coins));
    }

    public static TheoryData<CashCountRequest, string, string> BadRequests
    {
        get
        {
            var data = new TheoryData<CashCountRequest, string, string>
            {
                { Count(starting: null), "startingCash", "Enter the starting cash." },
                { Count(b1000: -1), "bills1000", BadQuantity },
                { Count(b500: 10_000), "bills500", BadQuantity },
                { Count(b200: -1), "bills200", BadQuantity },
                { Count(b100: 10_000), "bills100", BadQuantity },
                { Count(b50: -1), "bills50", BadQuantity },
                { Count(b20: 10_000), "bills20", BadQuantity },
                { Count(cashOut: 1m), "cashOutReason", "Say what the cash was for." },
                { Count(cashOut: 1m, reason: "  "), "cashOutReason", "Say what the cash was for." },
                { Count(cashOut: 1m, reason: new string('a', 201)), "cashOutReason", "Must be 200 characters or fewer." },
                // A validation failure is reported before the day or "already counted" conflicts.
                { Count(replaces: 7, date: Today.AddDays(-1), coins: -1m), "coins", BadAmount },
            };
            foreach (var amount in new[] { -0.01m, 10_000_000m, 1.005m })
            {
                data.Add(Count(coins: amount), "coins", BadAmount);
                data.Add(Count(starting: amount), "startingCash", BadAmount);
                data.Add(Count(cashOut: amount, reason: "x"), "cashOut", BadAmount);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(BadRequests))]
    public async Task A_bad_count_is_a_400_keyed_by_the_field(CashCountRequest request, string field, string message)
    {
        var (host, owner) = await StartAsync();
        using var scope = host;

        var response = await owner.PutJsonAsync(TodayUrl, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = Assert.Single(await SettingsApi.ErrorsAsync(response));
        Assert.Equal(field, error.Key);
        Assert.Equal([message], error.Value);
        Assert.Equal(0, await RowsAsync());
    }

    [Fact]
    public async Task The_largest_amounts_are_accepted_and_a_reason_without_cash_out_is_dropped()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;

        var saved = await SaveAsync(owner, Count(
            b20: 9999, coins: 9_999_999.99m, starting: 9_999_999.99m, reason: new string('a', 201)));

        Assert.Equal((9999, 9_999_999.99m, 9_999_999.99m, null),
            (saved.Bills20, saved.Coins, saved.StartingCash, saved.CashOutReason));
    }

    [Fact]
    public async Task A_recount_replaces_the_count_it_names_and_no_other()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;
        await SaveAsync(owner, Count(coins: 10m));

        foreach (int? replaces in new int?[] { null, 2 })
            Assert.Equal(AlreadyCounted,
                await WalkInSupport.ConflictTitleAsync(await owner.PutJsonAsync(TodayUrl, Count(replaces, coins: 99m))));
        var unchanged = (await TodayAsync(owner)).Count!;
        Assert.Equal((1, 10m), (unchanged.Attempt, unchanged.Coins));

        var second = await SaveAsync(owner, Count(replaces: 1, coins: 20m));

        Assert.Equal((2, 20m), (second.Attempt, second.Coins));
        Assert.Equal(1, await RowsAsync());
        Assert.Equal(AlreadyCounted,
            await WalkInSupport.ConflictTitleAsync(await owner.PutJsonAsync(TodayUrl, Count(replaces: 1, coins: 30m))));
        Assert.Equal(20m, (await TodayAsync(owner)).Count!.Coins);
    }

    [Fact]
    public async Task Two_first_counts_at_once_leave_one_row()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;

        var responses = await Task.WhenAll(
            owner.PutJsonAsync(TodayUrl, Count(coins: 1m)), owner.PutJsonAsync(TodayUrl, Count(coins: 2m)));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        Assert.Equal(AlreadyCounted,
            await WalkInSupport.ConflictTitleAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict)));
        Assert.Equal(1, await RowsAsync());
        await AssertOnlyTheWinnerWasAuditedAsync("cash.counted", responses);
    }

    [Fact]
    public async Task Two_recounts_at_once_replace_the_count_once()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;
        await SaveAsync(owner, Count(coins: 1m));
        await factory.WithDbAsync(db => db.AuditEntries.Where(a => a.Action.StartsWith("cash.")).ExecuteDeleteAsync());

        var responses = await Task.WhenAll(
            owner.PutJsonAsync(TodayUrl, Count(replaces: 1, coins: 2m)), owner.PutJsonAsync(TodayUrl, Count(replaces: 1, coins: 3m)));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        Assert.Equal(AlreadyCounted,
            await WalkInSupport.ConflictTitleAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict)));
        Assert.Equal(2, await factory.WithDbAsync(async db => (await db.CashCounts.SingleAsync()).Attempt));
        await AssertOnlyTheWinnerWasAuditedAsync("cash.recounted", responses);
    }

    /// <summary>One <c>cash.*</c> entry, naming the amount of the request that was saved.</summary>
    private async Task AssertOnlyTheWinnerWasAuditedAsync(string action, HttpResponseMessage[] responses)
    {
        var winner = await responses.Single(r => r.StatusCode == HttpStatusCode.OK).ReadAsAsync<CashCountDto>();
        var entry = Assert.Single(await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking()
            .Where(a => a.Action.StartsWith("cash.")).ToListAsync()));
        Assert.Equal(action, entry.Action);
        Assert.Contains($"₱{winner.Counted:0.00} cash", entry.Summary);
    }

    [Fact]
    public async Task A_count_for_another_day_is_refused()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;

        foreach (var date in new[] { Today.AddDays(-1), Today.AddDays(1) })
            Assert.Equal(DayChanged,
                await WalkInSupport.ConflictTitleAsync(await owner.PutJsonAsync(TodayUrl, Count(date: date))));

        Assert.Equal(0, await RowsAsync());
    }

    [Theory]
    [InlineData("record")]
    [InlineData("void")]
    [InlineData("payment")]
    public async Task A_cash_sale_changed_after_the_count_is_flagged(string change)
    {
        var (host, owner) = await StartAsync();
        using var scope = host;
        var product = await WalkInSupport.ProductAsync(factory, owner, stock: 5);
        var sale = await WalkInSupport.RecordAsync(owner, WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 10m)));
        var saved = await SaveAsync(owner, Count(coins: 10m));
        Assert.Equal((false, 0m, 0m), (saved.SalesChanged, saved.Difference, saved.DifferenceNow));

        if (change == "record")
            await WalkInSupport.RecordAsync(owner, WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 10m)));
        else if (change == "void")
            (await owner.PostJsonAsync($"{WalkInSupport.Url}/{sale.Id}/void", new VoidSaleRequest("Wrong item"))).EnsureSuccessStatusCode();
        else
            (await owner.PutJsonAsync($"{WalkInSupport.Url}/{sale.Id}/payment", new SalePaymentRequest("GCash", null))).EnsureSuccessStatusCode();

        var now = (await TodayAsync(owner)).Count!;
        // A sale more leaves the drawer short; a sale less (voided, or not cash after all) leaves it over. A void keeps the sale
        // among the cash sales and adds a refund.
        var differenceNow = change == "record" ? -10m : 10m;
        Assert.Equal((true, 0m, differenceNow, 10m), (now.SalesChanged, now.Difference, now.DifferenceNow, now.CashSales));
    }

    [Fact]
    public async Task Counts_and_recounts_are_audited()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;
        await AddSaleAsync(await ProductAsync(), PhMidnight(Today), 100m);
        await SaveAsync(owner, Count(b100: 1, coins: 5m, starting: 25m));
        await SaveAsync(owner, Count(replaces: 1, b100: 1, coins: 25m, starting: 25m));
        await SaveAsync(owner, Count(replaces: 2, b100: 1, coins: 30m, starting: 25m, cashOut: 0m));

        var entries = await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking()
            .Where(a => a.Action.StartsWith("cash.")).OrderBy(a => a.Summary.StartsWith("Counted the")).ThenBy(a => a.Summary).ToListAsync());

        Assert.Equal(
            [
                ("cash.counted", "Counted ₱105.00 cash: short by ₱20.00"),
                ("cash.recounted", "Counted the cash again: ₱125.00 cash, matches"),
                ("cash.recounted", "Counted the cash again: ₱130.00 cash, over by ₱5.00"),
            ],
            entries.Select(e => (e.Action, e.Summary)));
        Assert.All(entries, e => Assert.Equal((AuditAreas.Sales, "CashCount"), (e.Area, e.TargetType)));
        Assert.Equal(
            [
                new AuditChange("Coins", "₱5.00", "₱25.00"),
                new AuditChange("Counted", "₱105.00", "₱125.00"),
                new AuditChange("Difference", "-₱20.00", "₱0.00"),
            ],
            entries[1].Changes);
    }

    [Fact]
    public async Task The_list_has_the_earlier_days_newest_first_sorted_filtered_and_paged()
    {
        var (host, owner) = await StartAsync();
        using var scope = host;
        // Label: A is three days ago, B two days ago, C yesterday. Today is never listed.
        // C is all bills and every kind of expected amount; A and B are just above and below it in coins and starting cash only.
        // So a wrong factor or sign in the database's sums moves C past one of them.
        await factory.WithDbAsync(async db =>
        {
            CashCount Row(int daysAgo, string by, decimal coins = 0, decimal starting = 0) => new()
            {
                Date = Today.AddDays(-daysAgo), Coins = coins, StartingCash = starting, CountedBy = by, CountedAt = Noon(Today.AddDays(-daysAgo)),
            };
            var bills = Row(1, "al", starting: 100m); // counted 3,370, expected 130, difference 3,240
            (bills.Bills1000, bills.Bills500, bills.Bills200, bills.Bills100, bills.Bills50, bills.Bills20) = (1, 2, 3, 4, 5, 6);
            (bills.CashSales, bills.Refunds, bills.CashOut) = (40m, 7m, 3m);
            db.CashCounts.AddRange(
                Row(3, "bea", coins: 3370.50m, starting: 129.50m), // expected 129.50, difference 3,241
                Row(2, "Carl", coins: 3369.50m, starting: 130.50m), // expected 130.50, difference 3,239
                bills,
                Row(0, "zed", coins: 1m, starting: 1m));
            await db.SaveChangesAsync();
        });
        await AddSaleAsync(await ProductAsync(), Noon(Today.AddDays(-1)), 7m);

        async Task<string> Order(string query)
        {
            var labels = "";
            for (var page = 1; ; page++)
            {
                var result = await ReportsSupport.GetAsync<PagedResult<CashCountDto>>(owner, $"{Url}?page={page}&pageSize=2{query}");
                labels += string.Concat(result.Items.Select(c => "-CBA"[Today.DayNumber - c.Date.DayNumber]));
                if (result.Items.Count == 0 || labels.Length >= result.Total) return labels;
            }
        }

        Assert.Equal("CBA", await Order(""));
        Assert.Equal("ABC", await Order("&sort=date"));
        Assert.Equal("CBA", await Order("&sort=date&dir=desc"));
        Assert.Equal("ACB", await Order("&sort=expected"));
        Assert.Equal("BCA", await Order("&sort=expected&dir=desc"));
        Assert.Equal("BCA", await Order("&sort=counted"));
        Assert.Equal("ACB", await Order("&sort=counted&dir=desc"));
        Assert.Equal("BCA", await Order("&sort=difference"));
        Assert.Equal("ACB", await Order("&sort=difference&dir=desc"));
        Assert.Equal("CAB", await Order("&sort=countedBy"));
        Assert.Equal("BAC", await Order("&sort=countedby&dir=desc"));
        Assert.Equal("CB", await Order($"&from={Iso(Today.AddDays(-2))}&to={Iso(Today.AddDays(5))}"));
        Assert.Equal("BA", await Order($"&to={Iso(Today.AddDays(-2))}"));
        Assert.Equal("B", await Order($"&from={Iso(Today.AddDays(-2))}&to={Iso(Today.AddDays(-2))}"));

        var yesterday = (await ReportsSupport.GetAsync<PagedResult<CashCountDto>>(owner, Url)).Items[0];
        Assert.Equal((true, 3240m, 3266m, "al"), (yesterday.SalesChanged, yesterday.Difference, yesterday.DifferenceNow, yesterday.CountedBy));
    }

    [Theory]
    [InlineData("from=soon", "from")]
    [InlineData("to=2026-13-01", "to")]
    [InlineData("from=2026-11-02&to=2026-11-01", "from")]
    [InlineData("sort=coins", "sort")]
    [InlineData("dir=up", "dir")]
    public async Task A_bad_list_query_is_a_400_keyed_by_the_parameter(string query, string field)
    {
        var (host, owner) = await StartAsync();
        using var scope = host;

        Assert.Equal([field], (await ReportsSupport.BadRequestErrorsAsync(owner, $"{Url}?{query}")).Keys);
    }

    [Fact]
    public async Task Counting_needs_record_sales_and_the_earlier_counts_need_sales_too()
    {
        var (host, _) = await StartAsync();
        using var scope = host;
        var staff = await SignInAsync(host, await factory.CreateUserAsync(Roles.Staff));
        var salesOnlyRole = await factory.CreateCustomRoleAsync(null, Permissions.Sales);
        var salesOnly = await SignInAsync(host, await factory.CreateUserAsync(salesOnlyRole));

        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync(TodayUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.PutJsonAsync(TodayUrl, Count())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesOnly.GetAsync(TodayUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesOnly.PutJsonAsync(TodayUrl, Count(replaces: 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesOnly.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.CreateClient().GetAsync(TodayUrl)).StatusCode);
    }
}
