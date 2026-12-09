using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;

namespace MedicalDepot.Api.Tests;

public class ReportsOpenInquiriesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/reports/open-inquiries";

    [Fact]
    public async Task Counts_open_inquiries_by_age_with_inclusive_lower_bounds_and_ignores_closed_ones()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var product = await ReportsSupport.AddProductAsync(factory, "Any");
        var oneMinute = TimeSpan.FromMinutes(1);
        (TimeSpan Age, InquiryStatus Status)[] ages =
        [
            (TimeSpan.FromDays(1) - oneMinute, InquiryStatus.New),      // under 1 day
            (TimeSpan.FromDays(1), InquiryStatus.New),                  // 1 day exactly: 1 to 3
            (TimeSpan.FromDays(3) - oneMinute, InquiryStatus.Contacted),
            (TimeSpan.FromDays(3), InquiryStatus.New),                  // 3 days exactly: 3 to 7
            (TimeSpan.FromDays(7) - oneMinute, InquiryStatus.New),
            (TimeSpan.FromDays(7), InquiryStatus.New),                  // 7 days exactly: 7 or more
            (TimeSpan.FromDays(30), InquiryStatus.Contacted),
            (TimeSpan.FromDays(10), InquiryStatus.Closed),              // closed: not counted
        ];
        foreach (var (age, status) in ages)
            await ReportsSupport.AddInquiryAsync(factory, now - age, status, (product, 1));

        var report = await ReportsSupport.GetAsync<OpenInquiries>(owner, Url);

        Assert.Equal((1, 2, 2, 2), (report.Under1Day, report.OneToThreeDays, report.ThreeToSevenDays, report.SevenDaysOrMore));
        Assert.Equal(7, report.Oldest.Count);
        Assert.Equal(720, report.Oldest[0].AgeHours); // the 30-day-old one is first
        Assert.Equal(InquiryStatus.Contacted, report.Oldest[0].Status);
        Assert.Equal(1, report.Oldest[0].ItemCount);
        Assert.Equal(report.Oldest.OrderBy(o => o.CreatedAt).Select(o => o.Id), report.Oldest.Select(o => o.Id));
        Assert.DoesNotContain(report.Oldest, o => o.Status == InquiryStatus.Closed);
    }

    [Fact]
    public async Task The_oldest_list_is_capped_at_ten_and_counts_every_line()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var now = ReportsSupport.Now();
        using var host = ReportsSupport.HostAt(factory, new MutableClock(now));
        var owner = await ReportsSupport.SignInAsync(host);
        var a = await ReportsSupport.AddProductAsync(factory, "A");
        var b = await ReportsSupport.AddProductAsync(factory, "B");
        for (var i = 1; i <= 12; i++)
            await ReportsSupport.AddInquiryAsync(factory, now.AddHours(-i), InquiryStatus.New, (a, 1), (b, 2));

        var report = await ReportsSupport.GetAsync<OpenInquiries>(owner, Url);

        Assert.Equal(12, report.Under1Day + report.OneToThreeDays);
        Assert.Equal(10, report.Oldest.Count);
        Assert.Equal(12, report.Oldest[0].AgeHours);
        Assert.Equal(3, report.Oldest[^1].AgeHours);
        Assert.All(report.Oldest, o => Assert.Equal(2, o.ItemCount));
    }

    [Fact]
    public async Task No_open_inquiries_gives_zeroes_and_an_empty_list()
    {
        await ReportsSupport.ClearInquiriesAsync(factory);
        var owner = await factory.ClientAsync(Roles.Owner);

        var report = await ReportsSupport.GetAsync<OpenInquiries>(owner, Url);

        Assert.Equal((0, 0, 0, 0), (report.Under1Day, report.OneToThreeDays, report.ThreeToSevenDays, report.SevenDaysOrMore));
        Assert.Empty(report.Oldest);
    }
}
