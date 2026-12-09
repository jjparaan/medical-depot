using MedicalDepot.Application.Reports;

namespace MedicalDepot.Application.Tests.Domain;

public class ReportRangeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 6, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("7", 7)]
    [InlineData("1", 1)]
    [InlineData("3650", 3650)]
    [InlineData(" 30 ", 30)]
    [InlineData("007", 7)]
    public void A_day_count_from_1_to_3650_is_accepted(string text, int days)
    {
        Assert.Equal(days, ReportRange.Parse(text, 30)!.Days);
    }

    [Theory]
    [InlineData("all")]
    [InlineData("ALL")]
    [InlineData(" All ")]
    public void All_is_all_time_in_any_case(string text)
    {
        var range = ReportRange.Parse(text, 30)!;

        Assert.True(range.IsAllTime);
        Assert.Null(range.Days);
        Assert.Null(range.Start(Now));
        Assert.Null(range.Previous(Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_missing_range_means_the_default(string? text)
    {
        Assert.Equal(90, ReportRange.Parse(text, 90)!.Days);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3651")]
    [InlineData("-1")]
    [InlineData("+7")]
    [InlineData("1.5")]
    [InlineData("7days")]
    [InlineData("abc")]
    [InlineData("99999999999")]
    public void Anything_else_is_null(string text)
    {
        Assert.Null(ReportRange.Parse(text, 30));
    }

    [Fact]
    public void The_window_is_the_last_n_days_and_the_previous_window_the_n_days_before()
    {
        var range = ReportRange.Parse("7", 30)!;

        Assert.Equal(Now.AddDays(-7), range.Start(Now));
        var previous = range.Previous(Now)!.Value;
        Assert.Equal(Now.AddDays(-14), previous.Start);
        Assert.Equal(Now.AddDays(-7), previous.End);
    }

    [Fact]
    public void The_invalid_range_error_is_keyed_range()
    {
        var errors = ReportRange.InvalidRange().ToDictionary();

        Assert.Equal(["Choose a number of days from 1 to 3,650, or all."], errors["range"]);
    }

    [Theory]
    [InlineData(new[] { 7, 30, 90 }, 30)]
    [InlineData(new[] { 7, 14, 60, 180 }, 14)]   // |14-30| = 16 beats |60-30| = 30
    [InlineData(new[] { 20, 40 }, 40)]           // a tie goes to the larger
    [InlineData(new[] { 7 }, 7)]
    [InlineData(new[] { 1, 3650 }, 1)]
    public void The_default_is_the_configured_range_closest_to_30(int[] configured, int expected)
    {
        Assert.Equal(expected, ReportOptions.PickDefault(configured));
    }

    [Theory]
    [InlineData("2026-12-07", "2026-12-07")] // Monday
    [InlineData("2026-12-09", "2026-12-07")] // Wednesday
    [InlineData("2026-12-13", "2026-12-07")] // Sunday belongs to the week that began on Monday the 7th
    [InlineData("2026-12-14", "2026-12-14")]
    public void A_week_starts_on_monday(string date, string monday)
    {
        Assert.Equal(DateOnly.Parse(monday), PhilippineTime.WeekStart(DateOnly.Parse(date)));
    }

    [Fact]
    public void Dates_are_taken_at_utc_plus_8_and_weekdays_run_monday_to_sunday()
    {
        // 23:30 UTC on a Sunday is already Monday morning in the Philippines.
        var sundayNightUtc = new DateTimeOffset(2026, 12, 6, 23, 30, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 12, 7), PhilippineTime.DateOf(sundayNightUtc));
        Assert.Equal(0, PhilippineTime.WeekdayIndex(new DateOnly(2026, 12, 7)));
        Assert.Equal(6, PhilippineTime.WeekdayIndex(new DateOnly(2026, 12, 13)));
        Assert.Equal(TimeSpan.FromHours(8), PhilippineTime.Offset);
    }
}
