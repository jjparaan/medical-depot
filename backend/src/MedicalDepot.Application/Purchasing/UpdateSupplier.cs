using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

/// <summary>Edits a supplier, including turning it off and on. An edit that changes nothing records nothing.</summary>
public sealed class UpdateSupplier(IAppDbContext db, IAuditLog audit)
{
    public async Task<Result<SupplierDto>> ExecuteAsync(Guid id, SupplierRequest request)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id);
        if (supplier is null) return Result<SupplierDto>.NotFound();

        var (tidied, errors) = await SupplierRules.ValidateAsync(request, db, existingId: id);
        if (errors.Any) return errors;

        var before = SupplierDto.From(supplier);
        SupplierRules.Apply(supplier, tidied);
        var changes = new ChangeSet()
            .Add("Name", before.Name, supplier.Name)
            .Add("Contact person", before.ContactPerson, supplier.ContactPerson)
            .Add("Phone", before.Phone, supplier.Phone)
            .Add("Email", before.Email, supplier.Email)
            .Add("Notes", before.Notes, supplier.Notes)
            .Add("Active", before.IsActive, supplier.IsActive);
        if (changes.Any)
            audit.Record(new AuditRecord(
                AuditAreas.Purchasing, "supplier.updated", $"Edited supplier {supplier.Name}", "Supplier", supplier.Id.ToString(), supplier.Name,
                changes.ToList()));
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
