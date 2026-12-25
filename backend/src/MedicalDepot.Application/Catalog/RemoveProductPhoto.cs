using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

/// <summary>Removes a product's photo and any old image link. With neither there is nothing to do, and nothing is recorded.</summary>
public sealed class RemoveProductPhoto(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public async Task<Result<AdminProductDto>> ExecuteAsync(Guid id, CurrentUser user)
    {
        if (!await db.Products.AnyAsync(p => p.Id == id)) return Result<AdminProductDto>.NotFound();

        await using var transaction = await db.BeginTransactionAsync();
        await db.LockProductAsync(id);
        var product = await db.Products.FirstAsync(p => p.Id == id);
        if (product.PhotoUpdatedAt is not null || product.ImageUrl is not null)
        {
            await db.ProductPhotos.Where(p => p.ProductId == id).ExecuteDeleteAsync();
            product.PhotoUpdatedAt = null;
            product.ImageUrl = null;
            product.UpdatedAt = clock.GetUtcNow();
            audit.Record(new AuditRecord(
                AuditAreas.Products, "product.photo_removed", $"Removed the photo of {product.Name}",
                "Product", product.Id.ToString(), product.Name), user);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        return (await AdminProjection.LoadAsync(db, id))!;
    }
}
