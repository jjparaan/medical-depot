using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

/// <param name="ProductName">The name to freeze on the line; null takes the product's current name.</param>
internal sealed record SaleItem(Guid ProductId, string? ProductName, int Quantity, decimal UnitPrice);

/// <summary>What every recorded sale shares, with or without an inquiry: price limits, product locks, the stock check, lines and movements.</summary>
internal static class SaleWriter
{
    public const int MaxQuantity = 999;
    public const decimal MaxUnitPrice = 9_999_999.99m;
    public const string UnitPriceMessage = "Unit price must be 0 or more, with at most two decimals.";

    public static bool IsValidUnitPrice(decimal price) => price is >= 0 and <= MaxUnitPrice && decimal.Round(price, 2) == price;

    /// <summary>Locks every product in ascending id order (so two sales can never wait on each other). Call inside a transaction, after any inquiry lock.</summary>
    public static async Task LockProductsAsync(IAppDbContext db, IEnumerable<SaleItem> items)
    {
        foreach (var productId in items.Select(i => i.ProductId).Distinct().Order()) await db.LockProductAsync(productId);
    }

    /// <summary>
    /// Adds the sale with one frozen line per item and its Sold movements to the unit of work. Not enough stock for any item
    /// adds nothing and returns the sentence to show. Call after <see cref="LockProductsAsync"/>.
    /// A sale carrying a discount claim discounts the lines of eligible products, so it needs <paramref name="vatRegistered"/>.
    /// A claim that no line is eligible for adds nothing either, and goes into <paramref name="errors"/>: a product can have
    /// been unticked since the claim was first checked, and only what is read under the locks decides.
    /// </summary>
    public static async Task<string?> AddAsync(
        IAppDbContext db, Sale sale, IReadOnlyList<SaleItem> items, DateOnly today, bool? vatRegistered, ValidationErrors errors)
    {
        var productIds = items.Select(i => i.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        if (sale.DiscountType is not null && !products.Values.Any(p => p.SeniorPwdDiscount))
        {
            errors.Add("discount.type", SaleDiscount.NothingEligibleMessage);
            return null;
        }

        var slicesByItem = new Dictionary<int, List<BatchSlice>>(); // by position: two items may be equal records
        foreach (var group in items.Select((item, index) => (Item: item, Index: index)).GroupBy(x => x.Item.ProductId))
        {
            var product = products[group.Key];
            if (product.TracksExpiry)
            {
                // Lines of one product share the pool, so two lines for the same product cannot both take the last units.
                var pool = await BatchAllocator.PoolAsync(db, group.Key, today);
                var available = pool.Available;
                foreach (var (item, index) in group)
                {
                    var slices = pool.Take(item.Quantity);
                    if (slices is null) return $"Not enough unexpired stock for {product.Name}. Available: {available}.";
                    slicesByItem[index] = slices;
                }
            }
            else
            {
                var onHand = await StockLedger.OnHandAsync(db, group.Key);
                if (onHand < group.Sum(x => x.Item.Quantity)) return $"Not enough stock for {product.Name}. On hand: {onHand}.";
            }
        }

        var note = SaleNotes.Sold(sale);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var product = products[item.ProductId];
            var line = new SaleLine
            {
                ProductId = item.ProductId,
                ProductName = item.ProductName ?? product.Name,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                UnitCost = product.CostPrice,
            };
            if (sale.DiscountType is not null && product.SeniorPwdDiscount)
            {
                var amount = SeniorPwdDiscount.Apply(line.Quantity * line.UnitPrice, vatRegistered!.Value);
                line.VatRemoved = amount.VatRemoved;
                line.DiscountAmount = amount.Discount;
            }
            sale.Lines.Add(line);
            if (slicesByItem.TryGetValue(i, out var slices))
                foreach (var slice in slices)
                {
                    line.Allocations.Add(new SaleLineAllocation { BatchId = slice.BatchId, Quantity = slice.Quantity });
                    db.StockMovements.Add(StockLedger.Entry(item.ProductId, -slice.Quantity, StockReason.Sold, note, sale.SoldBy, sale.SoldAt, slice.BatchId));
                }
            else
                db.StockMovements.Add(StockLedger.Entry(item.ProductId, -item.Quantity, StockReason.Sold, note, sale.SoldBy, sale.SoldAt));
        }
        db.Sales.Add(sale);
        return null;
    }
}
