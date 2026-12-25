using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

/// <summary>Stores or replaces a product's photo. The type is decided from the bytes, never from what the client declared.</summary>
public sealed class SetProductPhoto(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public async Task<Result<AdminProductDto>> ExecuteAsync(Guid id, byte[] content, CurrentUser user)
    {
        if (!await db.Products.AnyAsync(p => p.Id == id)) return Result<AdminProductDto>.NotFound();
        if (content.Length > PhotoFormat.MaxBytes) return PhotoFormat.TooLarge();
        if (PhotoFormat.Detect(content) is not { } contentType)
            return new ValidationErrors().Add("photo", "The photo must be a JPEG, PNG or WebP picture.");

        // Under the product lock, so two uploads at once cannot both insert the row.
        await using var transaction = await db.BeginTransactionAsync();
        await db.LockProductAsync(id);
        var product = await db.Products.FirstAsync(p => p.Id == id);
        var photo = await db.ProductPhotos.FirstOrDefaultAsync(p => p.ProductId == id);
        var replaced = photo is not null;
        if (photo is null) db.ProductPhotos.Add(photo = new ProductPhoto { ProductId = id });
        photo.Content = content;
        photo.ContentType = contentType;

        var now = clock.GetUtcNow();
        product.PhotoUpdatedAt = now;
        product.UpdatedAt = now;
        audit.Record(new AuditRecord(
            AuditAreas.Products, "product.photo_uploaded",
            replaced ? $"Replaced the photo of {product.Name}" : $"Added a photo to {product.Name}",
            "Product", product.Id.ToString(), product.Name), user);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (await AdminProjection.LoadAsync(db, id))!;
    }
}
