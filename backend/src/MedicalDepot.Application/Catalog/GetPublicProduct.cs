using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

/// <summary>A published product by its slug; an unpublished or unknown slug is not found.</summary>
public sealed class GetPublicProduct(IAppDbContext db)
{
    public async Task<Result<CatalogProductDto>> ExecuteAsync(string slug)
    {
        var dto = await PublicProjection.Project(db, db.Products.AsNoTracking().Where(p => p.IsPublished && p.Slug == slug))
            .FirstOrDefaultAsync();
        return dto is null ? Result<CatalogProductDto>.NotFound() : dto;
    }
}
