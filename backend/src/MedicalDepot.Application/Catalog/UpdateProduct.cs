using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

/// <summary>Updates a product. The slug is deliberately left untouched so public links keep working.</summary>
public sealed class UpdateProduct(IAppDbContext db, TimeProvider clock, ISystemSettings settings, IAuditLog audit)
{
    public async Task<Result<AdminProductDto>> ExecuteAsync(Guid id, ProductRequest request)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null) return Result<AdminProductDto>.NotFound();

        var errors = await ProductRules.ValidateAsync(request, db, existingId: id, settings.GetDecimal(SettingNames.ProductMaxRetailPrice));
        if (errors.Any) return errors;

        // Read what is audited before Apply overwrites it; the category is shown by name, so look both names up now.
        var before = Fields.Of(product);
        var categoryNames = await db.Categories.AsNoTracking()
            .Where(c => c.Id == product.CategoryId || c.Id == request.CategoryId)
            .ToDictionaryAsync(c => c.Id, c => c.Name);

        ProductRules.Apply(product, request);
        var changes = Diff(before, Fields.Of(product), categoryNames);
        if (changes.Any)
            audit.Record(new AuditRecord(
                AuditAreas.Products, "product.updated", $"Edited product {product.Name}", "Product", product.Id.ToString(), product.Name, changes.ToList()));
        product.UpdatedAt = clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return errors.Add("sku", "SKU already exists.");
        }

        return (await AdminProjection.LoadAsync(db, id))!;
    }

    /// <summary>Every field <see cref="ProductRules.Apply"/> writes (the slug is never written there).</summary>
    private sealed record Fields(
        string Sku, string Name, string? GenericName, string? Manufacturer, string? Description, Guid CategoryId, ProductType ProductType,
        decimal Price, decimal CostPrice, bool IsPrescriptionOnly, bool IsPublished, string? ImageUrl, int ReorderLevel)
    {
        public static Fields Of(Product p) => new(
            p.Sku, p.Name, p.GenericName, p.Manufacturer, p.Description, p.CategoryId, p.ProductType,
            p.Price, p.CostPrice, p.IsPrescriptionOnly, p.IsPublished, p.ImageUrl, p.ReorderLevel);
    }

    private static ChangeSet Diff(Fields before, Fields after, Dictionary<Guid, string> categoryNames) => new ChangeSet()
        .Add("SKU", before.Sku, after.Sku)
        .Add("Name", before.Name, after.Name)
        .Add("Generic name", before.GenericName, after.GenericName)
        .Add("Manufacturer", before.Manufacturer, after.Manufacturer)
        .Add("Description", before.Description, after.Description)
        .Add("Category", categoryNames.GetValueOrDefault(before.CategoryId), categoryNames.GetValueOrDefault(after.CategoryId))
        .Add("Product type", before.ProductType, after.ProductType)
        .Add("Price", AuditText.Money(before.Price), AuditText.Money(after.Price))
        .Add("Cost price", AuditText.Money(before.CostPrice), AuditText.Money(after.CostPrice))
        .Add("Prescription only", before.IsPrescriptionOnly, after.IsPrescriptionOnly)
        .Add("Published", before.IsPublished, after.IsPublished)
        .Add("Image URL", before.ImageUrl, after.ImageUrl)
        .Add("Reorder level", before.ReorderLevel, after.ReorderLevel);
}
