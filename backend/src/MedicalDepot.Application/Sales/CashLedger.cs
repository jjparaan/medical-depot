using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

/// <summary>Cash that came in and went back on one day, by the sales on record now.</summary>
internal readonly record struct CashSums(decimal Sales, decimal Refunds);

internal static class CashLedger
{
    /// <summary>Per Philippine day; a day without cash is absent (use the default, zeros). One query, so both sums see the same sales.</summary>
    public static async Task<Dictionary<DateOnly, CashSums>> ByDayAsync(IAppDbContext db, DateOnly from, DateOnly to)
    {
        var (start, end) = (SalesDays.StartOf(from), SalesDays.StartOf(to.AddDays(1)));
        var rows = await db.Sales.AsNoTracking()
            .Where(s => s.PaymentMethod == PaymentMethod.Cash
                && ((s.SoldAt >= start && s.SoldAt < end) || (s.VoidedAt >= start && s.VoidedAt < end)))
            .Select(s => new { s.SoldAt, s.VoidedAt, Total = s.Lines.Sum(l => l.Quantity * l.UnitPrice - l.VatRemoved - l.DiscountAmount) })
            .ToListAsync();
        var sums = new Dictionary<DateOnly, CashSums>();
        void Add(DateTimeOffset at, decimal sales, decimal refunds)
        {
            if (at < start || at >= end) return;
            var day = PhilippineTime.DateOf(at);
            var sum = sums.GetValueOrDefault(day);
            sums[day] = new CashSums(sum.Sales + sales, sum.Refunds + refunds);
        }
        foreach (var row in rows)
        {
            Add(row.SoldAt, row.Total, 0);
            if (row.VoidedAt is { } voidedAt) Add(voidedAt, 0, row.Total);
        }
        return sums;
    }
}
