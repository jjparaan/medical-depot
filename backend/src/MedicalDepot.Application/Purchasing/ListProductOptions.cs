using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

public record ProductOptionDto(Guid Id, string Name, string Sku, decimal CostPrice, bool TracksExpiry);

/// <summary>
/// The products an order line can be for, by name, searched like the product list. Its own read so that a role with
/// purchasing but not products can still build an order.
/// </summary>
public sealed class ListProductOptions(IAppDbContext db, ITextSearch search)
{
    private const int Limit = 20;

    public async Task<Result<IReadOnlyList<ProductOptionDto>>> ExecuteAsync(string? term)
    {
        var query = db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
            query = search.WhereAnyContains(query, term.Trim(), p => p.Name, p => p.Sku, p => p.GenericName);

        return await query.OrderBy(p => p.Name).ThenBy(p => p.Id).Take(Limit)
            .Select(p => new ProductOptionDto(p.Id, p.Name, p.Sku, p.CostPrice, p.TracksExpiry))
            .ToListAsync();
    }
}
