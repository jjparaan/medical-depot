using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

public record ProductPhotoFile(byte[] Content, string ContentType);

/// <summary>A product's stored photo (published or not: the address holds the product's random id).</summary>
public sealed class GetProductPhoto(IAppDbContext db)
{
    public async Task<Result<ProductPhotoFile>> ExecuteAsync(Guid id) =>
        await db.ProductPhotos.AsNoTracking()
            .Where(p => p.ProductId == id)
            .Select(p => new ProductPhotoFile(p.Content, p.ContentType))
            .FirstOrDefaultAsync() is { } photo
            ? photo
            : Result<ProductPhotoFile>.NotFound();
}
