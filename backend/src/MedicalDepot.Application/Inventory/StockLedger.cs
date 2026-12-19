using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>The stock ledger's rules, shared by every use case that writes movements (manual movements, sales, voids).</summary>
internal static class StockLedger
{
    /// <summary>A message when the quantity's sign does not suit the reason (null when it does).</summary>
    public static string? SignError(StockReason reason, int quantityChange) =>
        reason is StockReason.Received or StockReason.Returned && quantityChange < 0 ? $"{reason} must be a positive quantity."
        : reason is StockReason.Sold or StockReason.Damaged or StockReason.Expired && quantityChange > 0 ? $"{reason} must be a negative quantity."
        : null;

    /// <summary>Stock on hand: the sum of every movement. Call it after locking the product row inside a transaction.</summary>
    public static async Task<int> OnHandAsync(IAppDbContext db, Guid productId) =>
        await db.StockMovements.Where(m => m.ProductId == productId).SumAsync(m => (int?)m.QuantityChange) ?? 0;

    /// <summary>A batch's balance: the sum of the movements that point at it. Call after locking the product row inside a transaction.</summary>
    public static async Task<int> BatchOnHandAsync(IAppDbContext db, Guid batchId) =>
        await db.StockMovements.Where(m => m.BatchId == batchId).SumAsync(m => (int?)m.QuantityChange) ?? 0;

    public static StockMovement Entry(
        Guid productId, int quantityChange, StockReason reason, string? note, string createdBy, DateTimeOffset at, Guid? batchId = null) => new()
    {
        ProductId = productId,
        BatchId = batchId,
        QuantityChange = quantityChange,
        Reason = reason,
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        CreatedBy = createdBy,
        CreatedAt = at,
    };

    /// <summary>The product's opening batch (lot OPENING, no expiry date): found, or added to the context when missing.</summary>
    public static async Task<StockBatch> GetOrCreateOpeningAsync(IAppDbContext db, Guid productId, DateTimeOffset at)
    {
        var key = StockBatch.KeyOf(StockBatch.OpeningLot);
        // An opening batch added earlier in this unit of work is not in the database yet.
        var pending = db.StockBatches.Local.FirstOrDefault(b => b.ProductId == productId && b.LotKey == key);
        if (pending is not null) return pending;
        var existing = await db.StockBatches.FirstOrDefaultAsync(b => b.ProductId == productId && b.LotKey == key);
        if (existing is not null) return existing;
        var batch = new StockBatch { ProductId = productId, LotNumber = StockBatch.OpeningLot, LotKey = key, CreatedAt = at };
        db.StockBatches.Add(batch);
        return batch;
    }
}
