using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Reports;

/// <summary>
/// One Philippine day's sales: totals, every sale (a voided one is marked and counted nowhere), items, discounts, payments and
/// the cash count.
/// The claimant's name and ID number are not read into the result.
/// </summary>
public sealed class GetSalesDay(IAppDbContext db, TimeProvider clock)
{
    public async Task<Result<SalesDayDto>> ExecuteAsync(string dayText)
    {
        var errors = new ValidationErrors();
        var parsed = SalesDays.Parse(dayText);
        if (parsed is null) errors.Add("day", SalesDays.BadDateMessage);
        else if (parsed > PhilippineTime.DateOf(clock.GetUtcNow())) errors.Add("day", "Day cannot be after today.");
        if (errors.Any) return errors;

        var day = parsed!.Value;
        var (start, end) = (SalesDays.StartOf(day), SalesDays.StartOf(day.AddDays(1)));
        var sales = await db.Sales.AsNoTracking().Include(s => s.Lines)
            .Where(s => s.SoldAt >= start && s.SoldAt < end)
            .OrderBy(s => s.SoldAt).ThenBy(s => s.Id)
            .ToListAsync();
        var completed = sales.Where(s => s.Status == SaleStatus.Completed).ToList();

        var inquiryIds = sales.Where(s => s.InquiryId != null).Select(s => s.InquiryId!.Value).ToList();
        var inquiryNames = await db.Inquiries.AsNoTracking()
            .Where(i => inquiryIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.CustomerName);

        var rows = sales.Select(s => new DaySaleRow(
            s.Id, s.SoldAt,
            s.InquiryId is { } inquiryId ? inquiryNames.GetValueOrDefault(inquiryId) : s.CustomerName,
            s.Source.ToString(), s.DiscountType?.ToString(), s.Status == SaleStatus.Voided,
            s.Lines.Sum(l => l.Net), s.SoldBy, s.PaymentMethod?.ToString(), s.PaymentReference)).ToList();

        // The lines are still in the order they were sold, so the last of a group carries the product's latest name.
        var items = completed.SelectMany(s => s.Lines)
            .GroupBy(l => l.ProductId)
            .Select(g =>
            {
                var revenue = g.Sum(l => l.Net);
                var cost = g.Sum(l => l.Quantity * l.UnitCost);
                return new DayItemRow(g.Key, g.Last().ProductName, g.Sum(l => l.Quantity), revenue, cost, revenue - cost);
            })
            .OrderByDescending(i => i.Revenue).ThenBy(i => i.Name)
            .ToList();

        var discounts = new[] { DiscountType.Senior, DiscountType.Pwd }.Select(type =>
        {
            var claimed = completed.Where(s => s.DiscountType == type).ToList();
            var totals = SalesDays.Totals(claimed);
            return new DayDiscountRow(type.ToString(), totals.SalesCount, totals.VatRemoved, totals.Discount);
        }).ToList();

        var count = await db.CashCounts.AsNoTracking().FirstOrDefaultAsync(c => c.Date == day);
        var cashCount = count is null ? null : CashCountDto.From(count, (await CashLedger.ByDayAsync(db, day, day)).GetValueOrDefault(day));

        return new SalesDayDto(day, SalesDays.Totals(completed), rows, items, discounts, SalesDays.Payments(completed), cashCount);
    }
}
