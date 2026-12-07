using MedicalDepot.Application.Catalog;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inventory;

namespace MedicalDepot.Api.Tests;

public static class TestData
{
    public static string NewSku() => "SKU-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    public static ProductRequest Product(Guid categoryId, string? sku = null) => new(
        Sku: sku ?? NewSku(),
        Name: "Paracetamol 500mg Tablet",
        GenericName: "Paracetamol",
        Manufacturer: "Acme Pharma",
        Description: "Pain reliever and fever reducer.",
        CategoryId: categoryId,
        ProductType: ProductType.Pharmacy,
        Price: 5.50m,
        CostPrice: 3.25m,
        IsPrescriptionOnly: false,
        IsPublished: true,
        ImageUrl: null,
        ReorderLevel: 10);

    public static async Task<CategoryDto> CreateCategoryAsync(HttpClient staff, string? name = null)
    {
        var response = await staff.PostJsonAsync("/api/admin/categories",
            new CategoryRequest(name ?? $"Category {Guid.NewGuid():N}"));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsAsync<CategoryDto>();
    }

    public static async Task<AdminProductDto> CreateProductAsync(HttpClient staff, ProductRequest request)
    {
        var response = await staff.PostJsonAsync("/api/admin/products", request);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsAsync<AdminProductDto>();
    }

    /// <summary>Writes a stock movement straight to the database (bypasses the API's business rules).</summary>
    public static Task AddStockAsync(ApiFactory factory, Guid productId, int quantity, StockReason reason = StockReason.Received) =>
        factory.WithDbAsync(async db =>
        {
            db.StockMovements.Add(new StockMovement
            {
                ProductId = productId,
                QuantityChange = quantity,
                Reason = reason,
                CreatedBy = "test",
                CreatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        });
}
