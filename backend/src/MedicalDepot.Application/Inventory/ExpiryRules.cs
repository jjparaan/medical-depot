using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Reports;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>A batch with stock that is expired or expires within the alert window.</summary>
public record FlaggedBatch(Guid BatchId, Guid ProductId, string ProductName, string Sku, string LotNumber, DateOnly ExpiryDate, int Quantity);

/// <summary>What "expired" and "expiring soon" mean, in one place (D15): the dashboard, the Products filter, the bell and the batch list all use it.</summary>
internal static class ExpiryRules
{
    public const int MaxYearsAhead = 20;

    /// <summary>Today's Philippine calendar date.</summary>
    public static DateOnly Today(TimeProvider clock) => PhilippineTime.DateOf(clock.GetUtcNow());

    /// <summary>Expired is the day after the expiry date; a batch with no expiry date is never flagged.</summary>
    public static BatchStatus StatusOf(DateOnly? expiry, DateOnly today, int alertDays) =>
        expiry is not { } date ? BatchStatus.Ok
        : date < today ? BatchStatus.Expired
        : date <= today.AddDays(alertDays) ? BatchStatus.ExpiringSoon
        : BatchStatus.Ok;

    /// <summary>Every batch with stock whose expiry date is on or before today plus <paramref name="alertDays"/>, soonest first.</summary>
    public static async Task<List<FlaggedBatch>> FlaggedAsync(IAppDbContext db, DateOnly today, int alertDays)
    {
        var horizon = today.AddDays(alertDays);
        var rows = await (
            from b in db.StockBatches.AsNoTracking()
            join p in db.Products.AsNoTracking() on b.ProductId equals p.Id
            where p.TracksExpiry && b.ExpiryDate != null && b.ExpiryDate <= horizon
            let quantity = db.StockMovements.Where(m => m.BatchId == b.Id).Sum(m => (int?)m.QuantityChange) ?? 0
            where quantity > 0
            select new FlaggedBatch(b.Id, p.Id, p.Name, p.Sku, b.LotNumber, b.ExpiryDate!.Value, quantity))
            .ToListAsync();
        return rows.OrderBy(r => r.ExpiryDate).ThenBy(r => r.ProductName, StringComparer.Ordinal).ThenBy(r => r.LotNumber, StringComparer.Ordinal).ToList();
    }
}
