using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record SaleProductOptionDto(Guid Id, string Name, string Sku, decimal Price, int Available, bool DiscountEligible);

/// <summary>
/// The products a sale line can be for, by name, published or not, with the units that can be sold now. Its own read so that
/// a role without the Products module can record a sale; cost is never included.
/// </summary>
public sealed class ListSaleProductOptions(IAppDbContext db, ITextSearch search, TimeProvider clock)
{
    private const int Limit = 20;

    public async Task<Result<IReadOnlyList<SaleProductOptionDto>>> ExecuteAsync(string? term)
    {
        var query = db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
            query = search.WhereAnyContains(query, term.Trim(), p => p.Name, p => p.Sku);

        var products = await query.OrderBy(p => p.Name).ThenBy(p => p.Id).Take(Limit)
            .Select(p => new
            {
                p.Id, p.Name, p.Sku, p.Price, p.TracksExpiry, p.SeniorPwdDiscount,
                OnHand = db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            })
            .ToListAsync();
        var sellable = await BatchAllocator.AvailableAsync(
            db, products.Where(p => p.TracksExpiry).Select(p => p.Id).ToList(), ExpiryRules.Today(clock));

        return products
            .Select(p => new SaleProductOptionDto(
                p.Id, p.Name, p.Sku, p.Price, p.TracksExpiry ? sellable.GetValueOrDefault(p.Id) : p.OnHand,
                p.SeniorPwdDiscount))
            .ToList();
    }
}
