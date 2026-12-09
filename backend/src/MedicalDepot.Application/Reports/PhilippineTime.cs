namespace MedicalDepot.Application.Reports;

/// <summary>
/// Report dates are Philippine time. The country has no daylight saving, so a fixed UTC+08:00 offset is exact; this is the
/// only place the offset is written.
/// </summary>
public static class PhilippineTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(8);

    /// <summary>The Philippine calendar date of an instant (23:00 UTC on Sunday is already Monday here).</summary>
    public static DateOnly DateOf(DateTimeOffset instant) => DateOnly.FromDateTime(instant.ToOffset(Offset).DateTime);

    /// <summary>Monday 0 .. Sunday 6.</summary>
    public static int WeekdayIndex(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;

    /// <summary>The Monday on or before <paramref name="date"/>.</summary>
    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-WeekdayIndex(date));
}
