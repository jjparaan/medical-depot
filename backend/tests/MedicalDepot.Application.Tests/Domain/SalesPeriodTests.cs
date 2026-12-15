using MedicalDepot.Application.Sales;

namespace MedicalDepot.Application.Tests.Domain;

public class SalesPeriodTests
{
    // 2026-12-14 20:00 UTC is already 2026-12-15 04:00 in the Philippines.
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 20, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null, SalesPeriod.Month)]
    [InlineData("", SalesPeriod.Month)]
    [InlineData("today", SalesPeriod.Today)]
    [InlineData("7d", SalesPeriod.Last7Days)]
    [InlineData("month", SalesPeriod.Month)]
    [InlineData("all", SalesPeriod.All)]
    public void Known_values_parse(string? text, SalesPeriod expected) => Assert.Equal(expected, SalesPeriodRules.Parse(text));

    [Theory]
    [InlineData("week")]
    [InlineData("TODAY ")]
    [InlineData("30d")]
    public void Unknown_values_do_not_parse(string text) => Assert.Null(SalesPeriodRules.Parse(text));

    [Fact]
    public void Today_starts_at_midnight_philippine_time()
    {
        // Philippine midnight of 15 Dec = 14 Dec 16:00 UTC.
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero), SalesPeriodRules.From(SalesPeriod.Today, Now));
    }

    [Fact]
    public void Seven_days_is_today_and_the_six_days_before_it() =>
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 16, 0, 0, TimeSpan.Zero), SalesPeriodRules.From(SalesPeriod.Last7Days, Now));

    [Fact]
    public void Month_starts_on_the_first_in_philippine_time() =>
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 16, 0, 0, TimeSpan.Zero), SalesPeriodRules.From(SalesPeriod.Month, Now));

    [Fact]
    public void A_late_utc_evening_on_the_last_day_of_a_month_is_already_next_month_here() =>
        // 2026-11-30 17:00 UTC = 2026-12-01 01:00 PH, so "this month" starts 2026-12-01 PH.
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 16, 0, 0, TimeSpan.Zero),
            SalesPeriodRules.From(SalesPeriod.Month, new DateTimeOffset(2026, 11, 30, 17, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void All_time_has_no_start() => Assert.Null(SalesPeriodRules.From(SalesPeriod.All, Now));
}
