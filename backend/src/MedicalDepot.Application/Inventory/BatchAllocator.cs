using MedicalDepot.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>Units taken from one batch.</summary>
public record BatchSlice(Guid BatchId, int Quantity);

/// <summary>The sellable stock of one product, soonest expiry first, which lines take from in turn.</summary>
public sealed class BatchPool(List<(Guid Id, int Left)> batches)
{
    public int Available => batches.Sum(b => b.Left);

    /// <summary>Takes <paramref name="quantity"/> from the front of the pool; null (and nothing taken) when the pool is short.</summary>
    public List<BatchSlice>? Take(int quantity)
    {
        if (quantity > Available) return null;
        var slices = new List<BatchSlice>();
        for (var i = 0; i < batches.Count && quantity > 0; i++)
        {
            var (id, left) = batches[i];
            var take = Math.Min(left, quantity);
            if (take == 0) continue;
            slices.Add(new BatchSlice(id, take));
            batches[i] = (id, left - take);
            quantity -= take;
        }
        return slices;
    }
}

internal static class BatchAllocator
{
    /// <summary>
    /// The batches that may be sold today: stock on hand, not expired (the expiry date itself is still sellable), ordered by
    /// expiry date with undated batches last, then lot number. Call after locking the product row inside a transaction.
    /// </summary>
    public static async Task<BatchPool> PoolAsync(IAppDbContext db, Guid productId, DateOnly today)
    {
        var rows = await SellableAsync(db, [productId], today);
        return new BatchPool(rows
            .OrderBy(r => r.ExpiryDate is null).ThenBy(r => r.ExpiryDate).ThenBy(r => r.LotNumber, StringComparer.Ordinal)
            .Select(r => (r.Id, r.Quantity))
            .ToList());
    }

    /// <summary>The units of each product that may be sold today; a product with none is left out. Informative only: it takes no lock.</summary>
    public static async Task<Dictionary<Guid, int>> AvailableAsync(IAppDbContext db, IReadOnlyCollection<Guid> productIds, DateOnly today) =>
        (await SellableAsync(db, productIds, today)).GroupBy(r => r.ProductId).ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity));

    private sealed record SellableBatch(Guid Id, Guid ProductId, string LotNumber, DateOnly? ExpiryDate, int Quantity);

    private static async Task<List<SellableBatch>> SellableAsync(IAppDbContext db, IReadOnlyCollection<Guid> productIds, DateOnly today)
    {
        var rows = await db.StockBatches.AsNoTracking()
            .Where(b => productIds.Contains(b.ProductId) && (b.ExpiryDate == null || b.ExpiryDate >= today))
            .Select(b => new SellableBatch(
                b.Id, b.ProductId, b.LotNumber, b.ExpiryDate,
                db.StockMovements.Where(m => m.BatchId == b.Id).Sum(m => (int?)m.QuantityChange) ?? 0))
            .ToListAsync();
        return rows.Where(r => r.Quantity > 0).ToList();
    }
}
