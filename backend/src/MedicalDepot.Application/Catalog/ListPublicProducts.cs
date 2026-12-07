using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

public record PublicProductQuery(string? Search, Guid? CategoryId, ProductType? Type, int Page, int? PageSize);

/// <summary>One page of published products, optionally searched (name, generic name, manufacturer) and filtered.</summary>
public sealed class ListPublicProducts(IAppDbContext db, ISystemSettings settings, ITextSearch search)
{
    /// <summary>The public list never shows more than this many products per page.</summary>
    public const int MaxPageSize = 48;

    public async Task<Result<PagedResult<CatalogProductDto>>> ExecuteAsync(PublicProductQuery request)
    {
        // The shop_page_size setting (1-48) is the default; the public list is capped at 48 per page.
        var (page, size) = Paging.Normalize(request.Page, request.PageSize, settings.GetInt(SettingNames.ShopPageSize), max: MaxPageSize);

        var query = db.Products.AsNoTracking().Where(p => p.IsPublished);
        if (!string.IsNullOrWhiteSpace(request.Search))
            query = search.WhereAnyContains(query, request.Search.Trim(), p => p.Name, p => p.GenericName, p => p.Manufacturer);
        if (request.CategoryId is { } category) query = query.Where(p => p.CategoryId == category);
        if (request.Type is { } productType) query = query.Where(p => p.ProductType == productType);

        var total = await query.CountAsync();
        var items = await PublicProjection.Project(db,
                query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page - 1) * size).Take(size))
            .ToListAsync();
        return new PagedResult<CatalogProductDto>(items, total, page, size);
    }
}
