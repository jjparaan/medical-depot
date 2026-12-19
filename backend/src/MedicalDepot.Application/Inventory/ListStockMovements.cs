using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

public record StockMovementDto(
    Guid Id, int QuantityChange, StockReason Reason, string? Note, string CreatedBy, DateTimeOffset CreatedAt,
    Guid? BatchId = null, string? LotNumber = null);

/// <summary>The most recent stock movements of a product (as many as the stock_history_rows setting allows), newest first.</summary>
public sealed class ListStockMovements(IAppDbContext db, ISystemSettings settings)
{
    public async Task<Result<List<StockMovementDto>>> ExecuteAsync(Guid productId)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId)) return Result<List<StockMovementDto>>.NotFound();

        return await db.StockMovements.AsNoTracking()
            .Where(m => m.ProductId == productId)
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Take(settings.GetInt(SettingNames.StockHistoryRows))
            .Select(m => new StockMovementDto(m.Id, m.QuantityChange, m.Reason, m.Note, m.CreatedBy, m.CreatedAt,
                m.BatchId, m.Batch == null ? null : m.Batch.LotNumber))
            .ToListAsync();
    }
}
