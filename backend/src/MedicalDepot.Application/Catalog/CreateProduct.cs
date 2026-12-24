using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Common;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

/// <summary>Creates a product with a unique slug built from its name.</summary>
public sealed class CreateProduct(IAppDbContext db, TimeProvider clock, ISystemSettings settings, IAuditLog audit)
{
    public async Task<Result<AdminProductDto>> ExecuteAsync(ProductRequest request)
    {
        var errors = await ProductRules.ValidateAsync(request, db, existingId: null, settings.GetDecimal(SettingNames.ProductMaxRetailPrice));
        if (errors.Any) return errors;

        var now = clock.GetUtcNow();
        var product = new Product
        {
            CreatedAt = now,
            UpdatedAt = now,
            SeniorPwdDiscount = request.ProductType == ProductType.Pharmacy, // unless the request says otherwise
        };
        ProductRules.Apply(product, request);

        // Recorded once, before the retries: a failed save leaves it pending and the retry commits it with the product,
        // while the refused paths below never save, so they leave no entry.
        audit.Record(new AuditRecord(
            AuditAreas.Products, "product.created", $"Created product {product.Name}", "Product", product.Id.ToString(), product.Name));

        // The slug is built from the name only (the SKU must never be public). A concurrent insert can still
        // win the same slug between the lookup and the save, so retry with a fresh lookup a few times.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            product.Slug = await NextSlugAsync(product.Name);
            db.Products.Add(product);
            try
            {
                await db.SaveChangesAsync();
                return (await AdminProjection.LoadAsync(db, product.Id))!;
            }
            catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
            {
                db.Entry(product).State = EntityState.Detached;
                if (await db.Products.AnyAsync(p => p.Sku == product.Sku))
                    return errors.Add("sku", "SKU already exists.");
            }
        }
        return errors.Add("name", "Could not create the product. Please try again.");
    }

    private async Task<string> NextSlugAsync(string name)
    {
        var baseSlug = Slugger.From(name);
        if (baseSlug.Length == 0) baseSlug = "product";
        var taken = await db.Products.AsNoTracking()
            .Where(p => p.Slug == baseSlug || p.Slug.StartsWith(baseSlug + "-"))
            .Select(p => p.Slug)
            .ToListAsync();
        return Slugger.Unique(name, taken.ToHashSet());
    }
}
