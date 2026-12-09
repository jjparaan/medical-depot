using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;

namespace MedicalDepot.Api.Tests;

public class ReportsTopInquiredTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/reports/top-inquired";

    [Fact]
    public async Task Ranks_by_distinct_inquiries_then_units_then_name_and_counts_closed_inquiries()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var alpha = await ReportsSupport.AddProductAsync(factory, "Alpha");
        var bravo = await ReportsSupport.AddProductAsync(factory, "Bravo");
        var charlie = await ReportsSupport.AddProductAsync(factory, "Charlie");
        var delta = await ReportsSupport.AddProductAsync(factory, "Delta");
        var mike = await ReportsSupport.AddProductAsync(factory, "Mike");
        var zulu = await ReportsSupport.AddProductAsync(factory, "Zulu");
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (alpha, 2), (bravo, 1), (zulu, 1), (mike, 1));
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-2), InquiryStatus.Contacted, (alpha, 1), (charlie, 5));
        // Closed counts too; Delta is on two lines of the same inquiry, which is one inquiry and two units.
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-3), InquiryStatus.Closed, (alpha, 1), (delta, 1), (delta, 1));

        var rows = await ReportsSupport.GetAsync<List<TopInquiredRow>>(owner, $"{Url}?range=7");

        Assert.Equal(["Alpha", "Charlie", "Delta", "Bravo", "Mike", "Zulu"], rows.Select(r => r.Name));
        Assert.Equal((3, 4), (rows[0].Inquiries, rows[0].Units));
        Assert.Equal((1, 5), (rows[1].Inquiries, rows[1].Units));
        Assert.Equal((1, 2), (rows[2].Inquiries, rows[2].Units));
        Assert.Equal(alpha.Id, rows[0].ProductId);
    }

    [Fact]
    public async Task Each_range_counts_its_own_window_and_the_previous_period()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var echo = await ReportsSupport.AddProductAsync(factory, "Echo");
        var foxtrot = await ReportsSupport.AddProductAsync(factory, "Foxtrot");
        foreach (var daysAgo in new[] { 1, 2, 10, 45 })
            await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-daysAgo), InquiryStatus.New, (echo, 1));
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (foxtrot, 1));

        var week = await ReportsSupport.GetAsync<List<TopInquiredRow>>(owner, $"{Url}?range=7");
        var month = await ReportsSupport.GetAsync<List<TopInquiredRow>>(owner, $"{Url}?range=30");
        var all = await ReportsSupport.GetAsync<List<TopInquiredRow>>(owner, $"{Url}?range=all");

        // 7 days: Echo at -1 and -2; the 7 days before hold the one at -10. Foxtrot has nothing before.
        Assert.Equal([("Echo", 2, (int?)1), ("Foxtrot", 1, 0)], week.Select(r => (r.Name, r.Inquiries, r.PreviousInquiries)));
        // 30 days: -1, -2, -10; the 30 days before hold the one at -45.
        Assert.Equal([("Echo", 3, (int?)1), ("Foxtrot", 1, 0)], month.Select(r => (r.Name, r.Inquiries, r.PreviousInquiries)));
        // All time has no previous period.
        Assert.Equal([("Echo", 4, (int?)null), ("Foxtrot", 1, null)], all.Select(r => (r.Name, r.Inquiries, r.PreviousInquiries)));
    }

    [Fact]
    public async Task The_window_start_is_inclusive_and_an_older_inquiry_is_left_out()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var golf = await ReportsSupport.AddProductAsync(factory, "Golf");
        var hotel = await ReportsSupport.AddProductAsync(factory, "Hotel");
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-7), InquiryStatus.New, (golf, 1));
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-7).AddSeconds(-1), InquiryStatus.New, (hotel, 1));

        var rows = await ReportsSupport.GetAsync<List<TopInquiredRow>>(owner, $"{Url}?range=7");

        Assert.Equal(["Golf"], rows.Select(r => r.Name));
    }

    [Fact]
    public async Task Without_a_range_the_configured_default_of_30_days_applies()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var igloo = await ReportsSupport.AddProductAsync(factory, "Igloo");
        var juliet = await ReportsSupport.AddProductAsync(factory, "Juliet");
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-20), InquiryStatus.New, (igloo, 1));
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-40), InquiryStatus.New, (juliet, 1));

        var rows = await ReportsSupport.GetAsync<List<TopInquiredRow>>(owner, Url);

        Assert.Equal(["Igloo"], rows.Select(r => r.Name));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3651")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("7days")]
    [InlineData("abc")]
    public async Task A_bad_range_is_a_400_keyed_range(string range)
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var errors = await ReportsSupport.BadRequestErrorsAsync(owner, $"{Url}?range={range}");

        Assert.Equal(["Choose a number of days from 1 to 3,650, or all."], errors["range"]);
    }

    [Fact]
    public async Task The_row_shows_the_products_current_name_not_the_one_on_the_inquiry()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var product = await ReportsSupport.AddProductAsync(factory, "Old name");
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (product, 1));
        await factory.WithDbAsync(async db =>
        {
            (await db.Products.FindAsync(product.Id))!.Name = "New name";
            await db.SaveChangesAsync();
        });

        var rows = await ReportsSupport.GetAsync<List<TopInquiredRow>>(owner, $"{Url}?range=7");

        Assert.Equal(["New name"], rows.Select(r => r.Name));
    }

    [Fact]
    public async Task Only_the_top_20_products_are_returned()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        for (var i = 0; i < 21; i++)
        {
            var product = await ReportsSupport.AddProductAsync(factory, $"Item {i:00}");
            await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (product, 1));
        }

        var rows = await ReportsSupport.GetAsync<List<TopInquiredRow>>(owner, $"{Url}?range=7");

        Assert.Equal(20, rows.Count);
        Assert.Equal("Item 00", rows[0].Name);
        Assert.DoesNotContain(rows, r => r.Name == "Item 20");
    }

    [Fact]
    public async Task No_inquiries_gives_an_empty_list()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var owner = await factory.ClientAsync(Roles.Owner);

        Assert.Empty(await ReportsSupport.GetAsync<List<TopInquiredRow>>(owner, $"{Url}?range=all"));
    }
}
