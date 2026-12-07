using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using MedicalDepot.Api.Settings;
using Microsoft.EntityFrameworkCore;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Catalog;

public record CatalogCategoryDto(Guid Id, string Name, string Slug, int ProductCount);

public record CatalogProductDto(
    Guid Id,
    string Slug,
    string Name,
    string? GenericName,
    string? Manufacturer,
    string? Description,
    Guid CategoryId,
    string CategoryName,
    ProductType ProductType,
    decimal Price,
    bool IsPrescriptionOnly,
    string? ImageUrl,
    bool InStock);

public static class PublicCatalogEndpoints
{
    public static IEndpointRouteBuilder MapPublicCatalog(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/catalog").AllowAnonymous();
        group.MapGet("/categories", ListCategories);
        group.MapGet("/products", ListProducts);
        group.MapGet("/products/{slug}", GetProduct);
        return app;
    }

    private static async Task<IResult> ListCategories(AppDbContext db) =>
        Results.Ok(await db.Categories.AsNoTracking()
            .Where(c => db.Products.Any(p => p.CategoryId == c.Id && p.IsPublished))
            .OrderBy(c => c.Name)
            .Select(c => new CatalogCategoryDto(
                c.Id, c.Name, c.Slug, db.Products.Count(p => p.CategoryId == c.Id && p.IsPublished)))
            .ToListAsync());

    private static async Task<IResult> ListProducts(
        AppDbContext db, SystemSettingsCache settings, string? search, Guid? categoryId, ProductType? type, int page = 1, int? pageSize = null)
    {
        // The shop_page_size setting (1-48) is the default; the public list is capped at 48 per page.
        (page, var size) = Paging.Normalize(page, pageSize, settings.GetInt(SettingNames.ShopPageSize), max: 48);

        var query = db.Products.AsNoTracking().Where(p => p.IsPublished);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = Like.Contains(search.Trim());
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern)
                || (p.GenericName != null && EF.Functions.ILike(p.GenericName, pattern))
                || (p.Manufacturer != null && EF.Functions.ILike(p.Manufacturer, pattern)));
        }
        if (categoryId is { } category) query = query.Where(p => p.CategoryId == category);
        if (type is { } productType) query = query.Where(p => p.ProductType == productType);

        var total = await query.CountAsync();
        var items = await Project(db,
                query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page - 1) * size).Take(size))
            .ToListAsync();
        return Results.Ok(new PagedResult<CatalogProductDto>(items, total, page, size));
    }

    private static async Task<IResult> GetProduct(string slug, AppDbContext db)
    {
        var dto = await Project(db, db.Products.AsNoTracking().Where(p => p.IsPublished && p.Slug == slug))
            .FirstOrDefaultAsync();
        return dto is null ? Results.NotFound() : Results.Ok(dto);
    }

    private static IQueryable<CatalogProductDto> Project(AppDbContext db, IQueryable<Product> query) =>
        query.Select(p => new CatalogProductDto(
            p.Id, p.Slug, p.Name, p.GenericName, p.Manufacturer, p.Description,
            p.CategoryId, p.Category!.Name, p.ProductType, p.Price, p.IsPrescriptionOnly, p.ImageUrl,
            (db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0) > 0));
}
