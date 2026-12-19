using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>A product's batches, soonest expiry first (no expiry date last), empty ones included.</summary>
public sealed class ListBatches(IAppDbContext db, ISystemSettings settings, TimeProvider clock)
{
    public async Task<Result<List<BatchDto>>> ExecuteAsync(Guid productId)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId)) return Result<List<BatchDto>>.NotFound();

        var today = ExpiryRules.Today(clock);
        var days = settings.GetInt(SettingNames.ExpiryAlertDays);
        var rows = await db.StockBatches.AsNoTracking()
            .Where(b => b.ProductId == productId)
            .Select(b => new
            {
                b.Id, b.LotNumber, b.ExpiryDate,
                Quantity = db.StockMovements.Where(m => m.BatchId == b.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            })
            .ToListAsync();
        return rows
            .OrderBy(r => r.ExpiryDate is null).ThenBy(r => r.ExpiryDate).ThenBy(r => r.LotNumber, StringComparer.Ordinal)
            .Select(r => new BatchDto(r.Id, r.LotNumber, r.ExpiryDate, r.Quantity, ExpiryRules.StatusOf(r.ExpiryDate, today, days)))
            .ToList();
    }
}
