using MedicalDepot.Application.Reports;

namespace MedicalDepot.Application.Sales;

public enum SalesPeriod { Today, Last7Days, Month, All }

/// <summary>The dashboard's fixed period choices and where each one starts, in Philippine time.</summary>
public static class SalesPeriodRules
{
    public static SalesPeriod? Parse(string? text) => text switch
    {
        null or "" => SalesPeriod.Month,
        "today" => SalesPeriod.Today,
        "7d" => SalesPeriod.Last7Days,
        "month" => SalesPeriod.Month,
        "all" => SalesPeriod.All,
        _ => null,
    };

    public static string Key(SalesPeriod period) => period switch
    {
        SalesPeriod.Today => "today",
        SalesPeriod.Last7Days => "7d",
        SalesPeriod.Month => "month",
        _ => "all",
    };

    /// <summary>The instant the period starts (Philippine midnight, as a UTC instant), or null for all time.</summary>
    public static DateTimeOffset? From(SalesPeriod period, DateTimeOffset now)
    {
        var today = PhilippineTime.DateOf(now);
        DateOnly? start = period switch
        {
            SalesPeriod.Today => today,
            SalesPeriod.Last7Days => today.AddDays(-6),
            SalesPeriod.Month => new DateOnly(today.Year, today.Month, 1),
            _ => null,
        };
        return start is { } day ? new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), PhilippineTime.Offset).ToUniversalTime() : null; // Npgsql only writes UTC instants
    }
}
