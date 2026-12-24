using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record SalesSummaryDto(string Period, DateTimeOffset? From, decimal Revenue, decimal Cost, decimal Profit, decimal? Margin, int SalesCount);

/// <summary>Revenue, cost and profit of the completed sales in a period. Voided sales are excluded; nothing is stored, it is all computed.</summary>
public sealed class GetSalesSummary(IAppDbContext db, TimeProvider clock)
{
    public async Task<Result<SalesSummaryDto>> ExecuteAsync(string? periodText)
    {
        if (SalesPeriodRules.Parse(periodText) is not { } period)
            return new ValidationErrors().Add("period", "Period must be today, 7d, month or all.");

        var from = SalesPeriodRules.From(period, clock.GetUtcNow());
        var sales = db.Sales.AsNoTracking().Where(s => s.Status == SaleStatus.Completed);
        if (from is { } start) sales = sales.Where(s => s.SoldAt >= start);

        var count = await sales.CountAsync();
        var lines = db.SaleLines.AsNoTracking().Where(l => sales.Any(s => s.Id == l.SaleId));
        var revenue = await lines.SumAsync(l => (decimal?)(l.Quantity * l.UnitPrice - l.VatRemoved - l.DiscountAmount)) ?? 0m;
        var cost = await lines.SumAsync(l => (decimal?)(l.Quantity * l.UnitCost)) ?? 0m;
        var profit = revenue - cost;
        decimal? margin = revenue == 0 ? null : decimal.Round(profit / revenue, 4);

        return new SalesSummaryDto(SalesPeriodRules.Key(period), from, revenue, cost, profit, margin, count);
    }
}
