using System.Net.Mail;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

public record SupplierDto(Guid Id, string Name, string? ContactPerson, string? Phone, string? Email, string? Notes, bool IsActive)
{
    public static SupplierDto From(Supplier s) => new(s.Id, s.Name, s.ContactPerson, s.Phone, s.Email, s.Notes, s.IsActive);
}

public record SupplierRequest(string? Name, string? ContactPerson, string? Phone, string? Email, string? Notes, bool IsActive = true);

/// <summary>The rules a supplier's fields follow, shared by create and update. Text is trimmed and a blank field is stored as null.</summary>
internal static class SupplierRules
{
    public const string DuplicateName = "A supplier with this name already exists.";

    /// <summary>What two names are compared by: outer spaces and letter case do not make a different supplier.</summary>
    public static string Key(string name) => name.Trim().ToUpperInvariant();

    /// <summary>The request with its text tidied, and the errors found in it. <paramref name="existingId"/> is the supplier being edited.</summary>
    public static async Task<(SupplierRequest Request, ValidationErrors Errors)> ValidateAsync(
        SupplierRequest request, IAppDbContext db, Guid? existingId)
    {
        var errors = new ValidationErrors();

        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0) errors.Add("name", "Name is required.");
        else if (name.Length > 150) errors.Add("name", "Name must be 150 characters or fewer.");
        else
        {
            var key = Key(name);
            if (await db.Suppliers.AnyAsync(s => s.NameKey == key && s.Id != existingId))
                errors.Add("name", DuplicateName);
        }

        var contactPerson = Clean(request.ContactPerson);
        if (contactPerson?.Length > 100) errors.Add("contactPerson", "Contact person must be 100 characters or fewer.");

        var phone = Clean(request.Phone);
        if (phone?.Length > 30) errors.Add("phone", "Phone number must be 30 characters or fewer.");

        // A bare address only: "Ana <ana@example.com>" parses as mail but is not an address to store.
        var email = Clean(request.Email);
        if (email is not null && (email.Length > 254 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email))
            errors.Add("email", "Email address is not valid.");

        var notes = Clean(request.Notes);
        if (notes?.Length > 1000) errors.Add("notes", "Notes must be 1000 characters or fewer.");

        return (new SupplierRequest(name, contactPerson, phone, email, notes, request.IsActive), errors);
    }

    public static void Apply(Supplier supplier, SupplierRequest tidied)
    {
        supplier.Name = tidied.Name!;
        supplier.NameKey = Key(tidied.Name!);
        supplier.ContactPerson = tidied.ContactPerson;
        supplier.Phone = tidied.Phone;
        supplier.Email = tidied.Email;
        supplier.Notes = tidied.Notes;
        supplier.IsActive = tidied.IsActive;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
