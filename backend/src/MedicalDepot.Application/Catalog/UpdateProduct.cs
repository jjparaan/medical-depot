using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

/// <summary>Updates a product. The slug is deliberately left untouched so public links keep working.</summary>
public sealed class UpdateProduct(IAppDbContext db, TimeProvider clock, ISystemSettings settings)
{
    public async Task<Result<AdminProductDto>> ExecuteAsync(Guid id, ProductRequest request)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null) return Result<AdminProductDto>.NotFound();

        var errors = await ProductRules.ValidateAsync(request, db, existingId: id, settings.GetDecimal(SettingNames.ProductMaxRetailPrice));
        if (errors.Any) return errors;

        ProductRules.Apply(product, request);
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
}
