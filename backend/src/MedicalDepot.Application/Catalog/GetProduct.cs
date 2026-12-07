using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Catalog;

/// <summary>Any product (published or not) by id.</summary>
public sealed class GetProduct(IAppDbContext db)
{
    public async Task<Result<AdminProductDto>> ExecuteAsync(Guid id) =>
        await AdminProjection.LoadAsync(db, id) is { } dto ? dto : Result<AdminProductDto>.NotFound();
}
