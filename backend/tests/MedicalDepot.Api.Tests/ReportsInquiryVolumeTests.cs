using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inquiries;

namespace MedicalDepot.Api.Tests;

public class ReportsInquiryVolumeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/reports/inquiry-volume";

    private static DateTimeOffset PhTime(DateOnly date, int hour, int minute) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, minute)), PhilippineTime.Offset).ToUniversalTime(); // Npgsql only writes UTC instants

    private async Task<(HttpClient Owner, DateTimeOffset Now, DateOnly PhToday, Product Product, IDisposable Host)> ArrangeAsync()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var product = await ReportsSupport.AddProductAsync(factory, "Any");
        return (owner, now, PhilippineTime.DateOf(now), product, host);
    }

    [Fact]
    public async Task A_short_range_gives_zero_filled_daily_buckets_split_at_philippine_midnight()
    {
        var (owner, now, today, product, host) = await ArrangeAsync();
        using var scope = host;
        var day = today.AddDays(-3);
        // 23:30 and 00:30 Philippine time are on different days, though both are on the same UTC date.
        await ReportsSupport.AddInquiryAsync(factory, PhTime(day, 23, 30), InquiryStatus.New, (product, 1));
        await ReportsSupport.AddInquiryAsync(factory, PhTime(day.AddDays(1), 0, 30), InquiryStatus.Closed, (product, 1));
        await ReportsSupport.AddInquiryAsync(factory, now, InquiryStatus.New, (product, 1));
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-8), InquiryStatus.New, (product, 1)); // outside 7 days

        var volume = await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=7");

        Assert.Equal(BucketSize.Day, volume.Granularity);
        Assert.Equal(3, volume.Total);
        Assert.Equal(8, volume.Buckets.Count); // today - 7 .. today
        Assert.Equal(today.AddDays(-7), volume.Buckets[0].Start);
        Assert.Equal(today, volume.Buckets[^1].Start);
        for (var i = 1; i < volume.Buckets.Count; i++)
            Assert.Equal(volume.Buckets[i - 1].Start.AddDays(1), volume.Buckets[i].Start);
        Assert.Equal(1, volume.Buckets.Single(b => b.Start == day).Count);
        Assert.Equal(1, volume.Buckets.Single(b => b.Start == day.AddDays(1)).Count);
        Assert.Equal(1, volume.Buckets.Single(b => b.Start == today).Count);
        Assert.Equal(3, volume.Buckets.Sum(b => b.Count));
        Assert.Equal(7, volume.Weekdays.Count);
        Assert.Equal(1, volume.Weekdays[PhilippineTime.WeekdayIndex(day)]);
        Assert.Equal(1, volume.Weekdays[PhilippineTime.WeekdayIndex(day.AddDays(1))]);
        Assert.Equal(1, volume.Weekdays[PhilippineTime.WeekdayIndex(today)]);
        Assert.Equal(3, volume.Weekdays.Sum());
    }

    [Fact]
    public async Task A_long_range_gives_weekly_buckets_that_start_on_monday_in_philippine_time()
    {
        var (owner, now, today, product, host) = await ArrangeAsync();
        using var scope = host;
        var monday = PhilippineTime.WeekStart(today).AddDays(-14);
        // Sunday 23:30 is the end of one week and Monday 00:30 the start of the next, though both are Sunday in UTC.
        await ReportsSupport.AddInquiryAsync(factory, PhTime(monday.AddDays(-1), 23, 30), InquiryStatus.New, (product, 1));
        await ReportsSupport.AddInquiryAsync(factory, PhTime(monday, 0, 30), InquiryStatus.New, (product, 1));

        var volume = await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=90");

        Assert.Equal(BucketSize.Week, volume.Granularity);
        Assert.Equal(2, volume.Total);
        Assert.All(volume.Buckets, b => Assert.Equal(DayOfWeek.Monday, b.Start.DayOfWeek));
        for (var i = 1; i < volume.Buckets.Count; i++)
            Assert.Equal(volume.Buckets[i - 1].Start.AddDays(7), volume.Buckets[i].Start);
        Assert.Equal(PhilippineTime.WeekStart(PhilippineTime.DateOf(now.AddDays(-90))), volume.Buckets[0].Start);
        Assert.Equal(PhilippineTime.WeekStart(today), volume.Buckets[^1].Start);
        Assert.Equal(1, volume.Buckets.Single(b => b.Start == monday.AddDays(-7)).Count);
        Assert.Equal(1, volume.Buckets.Single(b => b.Start == monday).Count);
        Assert.Equal(1, volume.Weekdays[6]); // Sunday
        Assert.Equal(1, volume.Weekdays[0]); // Monday
    }

    [Fact]
    public async Task Ranges_of_up_to_31_days_are_daily_and_longer_ones_weekly()
    {
        var (owner, _, _, _, host) = await ArrangeAsync();
        using var scope = host;

        Assert.Equal(BucketSize.Day, (await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=31")).Granularity);
        Assert.Equal(BucketSize.Week, (await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=32")).Granularity);
        Assert.Equal(BucketSize.Week, (await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=all")).Granularity);
    }

    [Fact]
    public async Task The_previous_total_counts_the_period_of_the_same_length_just_before_and_all_time_has_none()
    {
        var (owner, now, _, product, host) = await ArrangeAsync();
        using var scope = host;
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-1), InquiryStatus.New, (product, 1)); // this period
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-8), InquiryStatus.New, (product, 1)); // previous 7 days
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-9), InquiryStatus.New, (product, 1)); // previous 7 days
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-20), InquiryStatus.New, (product, 1)); // before both

        var week = await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=7");
        var all = await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=all");

        Assert.Equal((1, 2), (week.Total, week.PreviousTotal));
        Assert.Null(all.PreviousTotal);
    }

    [Fact]
    public async Task The_previous_total_is_given_even_when_this_period_has_no_inquiries()
    {
        var (owner, now, _, product, host) = await ArrangeAsync();
        using var scope = host;
        await ReportsSupport.AddInquiryAsync(factory, now.AddDays(-10), InquiryStatus.New, (product, 1));

        var volume = await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=7");

        Assert.Equal((0, 1), (volume.Total, volume.PreviousTotal));
    }

    [Fact]
    public async Task All_time_starts_at_the_week_of_the_first_inquiry()
    {
        var (owner, now, today, product, host) = await ArrangeAsync();
        using var scope = host;
        var first = now.AddDays(-400);
        await ReportsSupport.AddInquiryAsync(factory, first, InquiryStatus.New, (product, 1));

        var volume = await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=all");

        var firstWeek = PhilippineTime.WeekStart(PhilippineTime.DateOf(first));
        var thisWeek = PhilippineTime.WeekStart(today);
        Assert.Equal(1, volume.Total);
        Assert.Equal(firstWeek, volume.Buckets[0].Start);
        Assert.Equal(1, volume.Buckets[0].Count);
        Assert.Equal(thisWeek, volume.Buckets[^1].Start);
        Assert.Equal((thisWeek.DayNumber - firstWeek.DayNumber) / 7 + 1, volume.Buckets.Count);
    }

    [Fact]
    public async Task No_inquiries_gives_a_zero_total_no_buckets_and_seven_zero_weekdays_and_a_bad_range_is_a_400()
    {
        var (owner, _, _, _, host) = await ArrangeAsync();
        using var scope = host;

        var volume = await ReportsSupport.GetAsync<InquiryVolume>(owner, $"{Url}?range=30");

        Assert.Equal(0, volume.Total);
        Assert.Empty(volume.Buckets);
        Assert.Equal(new int[7], volume.Weekdays);
        Assert.Contains("range", await ReportsSupport.BadRequestErrorsAsync(owner, $"{Url}?range=0"));
    }
}
