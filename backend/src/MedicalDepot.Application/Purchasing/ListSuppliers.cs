using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

/// <summary>Every supplier, inactive ones included, by name ignoring case.</summary>
public sealed class ListSuppliers(IAppDbContext db)
{
    public async Task<Result<IReadOnlyList<SupplierDto>>> ExecuteAsync()
    {
        var suppliers = await db.Suppliers.AsNoTracking().OrderBy(s => s.NameKey).ToListAsync();
        return suppliers.Select(SupplierDto.From).ToList();
    }
}
