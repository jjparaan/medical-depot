using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

public record CatalogCategoryDto(Guid Id, string Name, string Slug, int ProductCount);

/// <summary>The categories that have at least one published product, with how many.</summary>
public sealed class ListPublicCategories(IAppDbContext db)
{
    public async Task<Result<List<CatalogCategoryDto>>> ExecuteAsync() =>
        await db.Categories.AsNoTracking()
            .Where(c => db.Products.Any(p => p.CategoryId == c.Id && p.IsPublished))
            .OrderBy(c => c.Name)
            .Select(c => new CatalogCategoryDto(
                c.Id, c.Name, c.Slug, db.Products.Count(p => p.CategoryId == c.Id && p.IsPublished)))
            .ToListAsync();
}
