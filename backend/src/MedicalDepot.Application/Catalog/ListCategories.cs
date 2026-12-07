using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

public record CategoryDto(Guid Id, string Name, string Slug);

/// <summary>Every category (admin), by name.</summary>
public sealed class ListCategories(IAppDbContext db)
{
    public async Task<Result<List<CategoryDto>>> ExecuteAsync() =>
        await db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Slug))
            .ToListAsync();
}
