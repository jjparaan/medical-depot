using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

/// <summary>The admin view of a product, including cost, the stock on hand (the sum of its stock movements) and the units placed purchase orders still owe.</summary>
public record AdminProductDto(
    Guid Id,
    string Sku,
    string Name,
    string Slug,
    string? GenericName,
    string? Manufacturer,
    string? Description,
    Guid CategoryId,
    string CategoryName,
    ProductType ProductType,
    decimal Price,
    decimal CostPrice,
    bool IsPrescriptionOnly,
    bool IsPublished,
    string? ImageUrl,
    int ReorderLevel,
    int StockOnHand,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool TracksExpiry,
    int OnOrder,
    bool SeniorPwdDiscount);

internal static class AdminProjection
{
    public static IQueryable<AdminProductDto> Project(IAppDbContext db, IQueryable<Product> query) =>
        query.Select(p => new AdminProductDto(
            p.Id, p.Sku, p.Name, p.Slug, p.GenericName, p.Manufacturer, p.Description,
            p.CategoryId, p.Category!.Name, p.ProductType, p.Price, p.CostPrice,
            p.IsPrescriptionOnly, p.IsPublished, PhotoAddress.For(p.Id, p.PhotoUpdatedAt, p.ImageUrl), p.ReorderLevel,
            db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            p.CreatedAt, p.UpdatedAt, p.TracksExpiry,
            db.PurchaseOrders
                .Where(o => o.Status == PurchaseOrderStatus.Ordered || o.Status == PurchaseOrderStatus.PartlyReceived)
                .SelectMany(o => o.Lines).Where(l => l.ProductId == p.Id)
                .Sum(l => (int?)(l.Quantity - l.ReceivedQuantity)) ?? 0,
            p.SeniorPwdDiscount));

    public static Task<AdminProductDto?> LoadAsync(IAppDbContext db, Guid id) =>
        Project(db, db.Products.AsNoTracking().Where(p => p.Id == id)).FirstOrDefaultAsync();
}
