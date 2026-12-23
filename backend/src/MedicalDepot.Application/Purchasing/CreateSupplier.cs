using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

/// <summary>Adds a supplier; its name (ignoring case and outer spaces) must be unused.</summary>
public sealed class CreateSupplier(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public async Task<Result<SupplierDto>> ExecuteAsync(SupplierRequest request)
    {
        var (tidied, errors) = await SupplierRules.ValidateAsync(request, db, existingId: null);
        if (errors.Any) return errors;

        var supplier = new Supplier { CreatedAt = clock.GetUtcNow() };
        SupplierRules.Apply(supplier, tidied);
        db.Suppliers.Add(supplier);
        audit.Record(new AuditRecord(
            AuditAreas.Purchasing, "supplier.created", $"Added supplier {supplier.Name}", "Supplier", supplier.Id.ToString(), supplier.Name));
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return errors.Add("name", SupplierRules.DuplicateName);
        }
        return SupplierDto.From(supplier);
    }
}
