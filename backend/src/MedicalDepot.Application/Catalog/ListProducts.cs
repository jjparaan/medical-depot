using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

public record AdminProductQuery(string? Search, Guid? CategoryId, bool LowStockOnly, int Page, int? PageSize, string? Expiry = null,
    string? Sort = null, string? Dir = null);

/// <summary>One page of all products (admin), optionally searched (name, SKU, generic name), filtered and limited to low stock or to products with expired / expiring-soon batches. By name unless asked otherwise.</summary>
public sealed class ListProducts(IAppDbContext db, ISystemSettings settings, ITextSearch search, TimeProvider clock)
{
    private static readonly string[] SortColumns = ["name", "sku", "category", "price", "stock"];

    public async Task<Result<PagedResult<AdminProductDto>>> ExecuteAsync(AdminProductQuery request)
    {
        var errors = new ValidationErrors();
        var sort = Sorting.Parse(request.Sort, request.Dir, SortColumns, errors);
        if (errors.Any) return errors;

        var (page, size) = Paging.Normalize(request.Page, request.PageSize, settings.GetInt(SettingNames.AdminProductsPageSize));

        var query = db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Search))
            query = search.WhereAnyContains(query, request.Search.Trim(), p => p.Name, p => p.Sku, p => p.GenericName);
        if (request.CategoryId is { } category) query = query.Where(p => p.CategoryId == category);
        if (request.LowStockOnly)
            query = query.Where(p =>
                (db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0) <= p.ReorderLevel);
        if (request.Expiry is "expired" or "soon")
        {
            var today = ExpiryRules.Today(clock);
            var flagged = await ExpiryRules.FlaggedAsync(db, today, settings.GetInt(SettingNames.ExpiryAlertDays));
            var ids = flagged
                .Where(f => request.Expiry == "expired" ? f.ExpiryDate < today : f.ExpiryDate >= today)
                .Select(f => f.ProductId).Distinct().ToList();
            query = query.Where(p => ids.Contains(p.Id));
        }

        var total = await query.CountAsync();
        var items = await AdminProjection.Project(db,
                Sorted(query, sort).Skip((page - 1) * size).Take(size))
            .ToListAsync();
        return new PagedResult<AdminProductDto>(items, total, page, size);
    }

    private IQueryable<Product> Sorted(IQueryable<Product> query, SortOrder? sort)
    {
        var desc = sort?.Descending ?? false;
        var sorted = sort?.Column switch
        {
            "sku" => query.OrderBy(p => p.Sku, desc).ThenBy(p => p.Name),
            "category" => query.OrderBy(p => p.Category!.Name, desc).ThenBy(p => p.Name),
            "price" => query.OrderBy(p => p.Price, desc).ThenBy(p => p.Name),
            "stock" => query
                .OrderBy(p => db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0, desc)
                .ThenBy(p => p.Name),
            _ => query.OrderBy(p => p.Name, desc),
        };
        return sorted.ThenBy(p => p.Id);
    }
}
