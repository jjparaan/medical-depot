using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Catalog;

namespace MedicalDepot.Application.Catalog;

/// <summary>The public view of a product: no SKU, cost or stock figure, only whether it is in stock.</summary>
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

internal static class PublicProjection
{
    public static IQueryable<CatalogProductDto> Project(IAppDbContext db, IQueryable<Product> query) =>
        query.Select(p => new CatalogProductDto(
            p.Id, p.Slug, p.Name, p.GenericName, p.Manufacturer, p.Description,
            p.CategoryId, p.Category!.Name, p.ProductType, p.Price, p.IsPrescriptionOnly,
            PhotoAddress.For(p.Id, p.PhotoUpdatedAt, p.ImageUrl),
            (db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0) > 0));
}
