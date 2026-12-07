using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

public record AdminProductQuery(string? Search, Guid? CategoryId, bool LowStockOnly, int Page, int? PageSize);

/// <summary>One page of all products (admin), optionally searched (name, SKU, generic name), filtered and limited to low stock.</summary>
public sealed class ListProducts(IAppDbContext db, ISystemSettings settings, ITextSearch search)
{
    public async Task<Result<PagedResult<AdminProductDto>>> ExecuteAsync(AdminProductQuery request)
    {
        var (page, size) = Paging.Normalize(request.Page, request.PageSize, settings.GetInt(SettingNames.AdminProductsPageSize));

        var query = db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Search))
            query = search.WhereAnyContains(query, request.Search.Trim(), p => p.Name, p => p.Sku, p => p.GenericName);
        if (request.CategoryId is { } category) query = query.Where(p => p.CategoryId == category);
        if (request.LowStockOnly)
            query = query.Where(p =>
                (db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0) <= p.ReorderLevel);

        var total = await query.CountAsync();
        var items = await AdminProjection.Project(db,
                query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page - 1) * size).Take(size))
            .ToListAsync();
        return new PagedResult<AdminProductDto>(items, total, page, size);
    }
}
