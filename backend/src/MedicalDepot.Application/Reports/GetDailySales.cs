using System.Globalization;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Reports;

/// <summary>Sales per Philippine day over a range, with each day's cash count. Voided sales are left out; nothing is stored.</summary>
public sealed class GetDailySales(IAppDbContext db, TimeProvider clock)
{
    public const int MaxDays = 92;

    public async Task<Result<DailySalesDto>> ExecuteAsync(string? fromText, string? toText)
    {
        var today = PhilippineTime.DateOf(clock.GetUtcNow());
        var errors = new ValidationErrors();
        var from = SalesDays.Parse(fromText);
        var to = SalesDays.Parse(toText);
        if (from is null) errors.Add("from", SalesDays.BadDateMessage);
        if (to is null) errors.Add("to", SalesDays.BadDateMessage);
        else if (to > today) errors.Add("to", "To cannot be after today.");
        if (from > to) errors.Add("from", "From cannot be after To.");
        else if (from is { } f && to is { } t && t.DayNumber - f.DayNumber >= MaxDays)
            errors.Add("from", $"Choose {MaxDays} days or fewer.");
        if (errors.Any) return errors;

        var (start, end) = (SalesDays.StartOf(from!.Value), SalesDays.StartOf(to!.Value.AddDays(1)));
        var sales = await db.Sales.AsNoTracking().Include(s => s.Lines)
            .Where(s => s.Status == SaleStatus.Completed && s.SoldAt >= start && s.SoldAt < end)
            .ToListAsync();
        var byDay = sales.ToLookup(s => PhilippineTime.DateOf(s.SoldAt));

        var counts = await db.CashCounts.AsNoTracking()
            .Where(c => c.Date >= from.Value && c.Date <= to.Value)
            .ToDictionaryAsync(c => c.Date);
        var sums = counts.Count == 0 ? [] : await CashLedger.ByDayAsync(db, from.Value, to.Value);

        var days = new List<DailySalesRow>();
        for (var day = to.Value; day >= from.Value; day = day.AddDays(-1))
        {
            var t = SalesDays.Totals(byDay[day].ToList());
            DayCashDto? cash = null;
            if (counts.TryGetValue(day, out var count))
            {
                var dto = CashCountDto.From(count, sums.GetValueOrDefault(day));
                cash = new DayCashDto(dto.Difference, dto.DifferenceNow, dto.SalesChanged);
            }
            days.Add(new DailySalesRow(day, t.SalesCount, t.Revenue, t.VatRemoved, t.Discount, t.Cost, t.Profit, cash));
        }

        return new DailySalesDto(from.Value, to.Value, days, SalesDays.Totals(sales), SalesDays.Payments(sales));
    }
}

/// <summary>What both sales reports share: reading a date, where a Philippine day starts, and the totals and payments of some sales.</summary>
internal static class SalesDays
{
    public const string BadDateMessage = "Enter a date as yyyy-MM-dd.";

    /// <summary>Null when not a date. 0001-01-01 counts as none: its Philippine midnight is before the first UTC instant.</summary>
    public static DateOnly? Parse(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            && day > DateOnly.MinValue ? day : null;

    /// <summary>Philippine midnight as a UTC instant (Npgsql only writes UTC).</summary>
    public static DateTimeOffset StartOf(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), PhilippineTime.Offset).ToUniversalTime();

    /// <summary>Totals of completed sales; the caller leaves voided ones out.</summary>
    public static SalesTotals Totals(IReadOnlyCollection<Sale> sales)
    {
        var lines = sales.SelectMany(s => s.Lines).ToList();
        var revenue = lines.Sum(l => l.Net);
        var cost = lines.Sum(l => l.Quantity * l.UnitCost);
        return new SalesTotals(sales.Count, revenue, lines.Sum(l => l.VatRemoved), lines.Sum(l => l.DiscountAmount), cost, revenue - cost);
    }

    /// <summary>
    /// Completed sales per payment method, only the methods that have some: in the enum's order, those without one last. The caller
    /// leaves voided ones out, so the totals add up to the revenue.
    /// </summary>
    public static List<PaymentRow> Payments(IReadOnlyCollection<Sale> sales) =>
        sales.GroupBy(s => s.PaymentMethod)
            .OrderBy(g => g.Key is null).ThenBy(g => g.Key)
            .Select(g => new PaymentRow(g.Key?.ToString(), g.Count(), g.SelectMany(s => s.Lines).Sum(l => l.Net)))
            .ToList();
}
