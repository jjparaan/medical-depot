using System.Globalization;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

public record ProductRequest(
    string Sku,
    string Name,
    string? GenericName,
    string? Manufacturer,
    string? Description,
    Guid? CategoryId,
    ProductType ProductType,
    decimal Price,
    decimal CostPrice,
    bool IsPrescriptionOnly,
    bool IsPublished,
    string? ImageUrl,
    int ReorderLevel,
    bool TracksExpiry = false,
    // Left out: a new product follows its type (medicine on, equipment off) and an existing one keeps its answer.
    bool? SeniorPwdDiscount = null);

/// <summary>The rules a product create or update must satisfy, and how a valid request is written onto the entity.</summary>
internal static class ProductRules
{
    public static async Task<ValidationErrors> ValidateAsync(
        ProductRequest request, IAppDbContext db, Guid? existingId, decimal maxPrice)
    {
        var errors = new ValidationErrors();

        var sku = request.Sku?.Trim().ToUpperInvariant() ?? "";
        if (sku.Length == 0) errors.Add("sku", "SKU is required.");
        else if (sku.Length > 50) errors.Add("sku", "SKU must be 50 characters or fewer.");
        else
        {
            var others = db.Products.Where(p => p.Sku == sku);
            if (existingId is { } self) others = others.Where(p => p.Id != self);
            if (await others.AnyAsync()) errors.Add("sku", "SKU already exists.");
        }

        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0) errors.Add("name", "Name is required.");
        else if (name.Length > 200) errors.Add("name", "Name must be 200 characters or fewer.");

        if (request.GenericName?.Length > 200) errors.Add("genericName", "Generic name must be 200 characters or fewer.");
        if (request.Manufacturer?.Length > 200) errors.Add("manufacturer", "Manufacturer must be 200 characters or fewer.");
        if (request.Description?.Length > 4000) errors.Add("description", "Description must be 4000 characters or fewer.");

        // The ceiling is the product_max_retail_price system setting; it applies to the cost price too.
        var maxText = maxPrice.ToString("N0", CultureInfo.InvariantCulture);
        if (request.Price < 0 || request.Price > maxPrice) errors.Add("price", $"Price must be between 0 and {maxText}.");
        if (request.CostPrice < 0 || request.CostPrice > maxPrice) errors.Add("costPrice", $"Cost price must be between 0 and {maxText}.");
        if (request.ReorderLevel < 0) errors.Add("reorderLevel", "Reorder level cannot be negative.");

        if (!Enum.IsDefined(request.ProductType)) errors.Add("productType", "Product type is invalid.");
        else if (request.IsPrescriptionOnly && request.ProductType != ProductType.Pharmacy)
            errors.Add("isPrescriptionOnly", "Only pharmacy products can be prescription-only.");

        if (!string.IsNullOrWhiteSpace(request.ImageUrl))
        {
            // https only: plain http images cause mixed-content warnings and let third-party hosts track public visitors.
            var valid = Uri.TryCreate(request.ImageUrl.Trim(), UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps;
            if (!valid) errors.Add("imageUrl", "Image URL must be a valid https URL.");
            else if (request.ImageUrl.Length > 500) errors.Add("imageUrl", "Image URL must be 500 characters or fewer.");
        }

        if (request.CategoryId is not { } categoryId || categoryId == Guid.Empty)
            errors.Add("categoryId", "Choose a category.");
        else if (!await db.Categories.AnyAsync(c => c.Id == categoryId))
            errors.Add("categoryId", "Category does not exist.");

        return errors;
    }

    /// <summary>Writes a validated request onto the entity (never the slug: it is set once, on create).</summary>
    public static void Apply(Product product, ProductRequest request)
    {
        product.Sku = request.Sku.Trim().ToUpperInvariant();
        product.Name = request.Name.Trim();
        product.GenericName = NullIfBlank(request.GenericName);
        product.Manufacturer = NullIfBlank(request.Manufacturer);
        product.Description = NullIfBlank(request.Description);
        product.CategoryId = request.CategoryId!.Value;
        product.ProductType = request.ProductType;
        product.Price = Math.Round(request.Price, 2);
        product.CostPrice = Math.Round(request.CostPrice, 2);
        product.IsPrescriptionOnly = request.IsPrescriptionOnly;
        product.IsPublished = request.IsPublished;
        product.ImageUrl = NullIfBlank(request.ImageUrl);
        product.ReorderLevel = request.ReorderLevel;
        product.TracksExpiry = request.TracksExpiry;
        product.SeniorPwdDiscount = request.SeniorPwdDiscount ?? product.SeniorPwdDiscount;
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
