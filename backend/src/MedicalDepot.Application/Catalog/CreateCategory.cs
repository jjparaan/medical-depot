using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Catalog;

public record CategoryRequest(string Name);

/// <summary>Creates a category; its name (ignoring case) and its slug must both be unused.</summary>
public sealed class CreateCategory(IAppDbContext db, IAuditLog audit)
{
    public async Task<Result<CategoryDto>> ExecuteAsync(CategoryRequest request)
    {
        var errors = new ValidationErrors();
        var name = request.Name?.Trim() ?? "";
        var slug = Slugger.From(name);
        if (name.Length == 0) errors.Add("name", "Name is required.");
        else if (name.Length > 100) errors.Add("name", "Name must be 100 characters or fewer.");
        else if (slug.Length == 0) errors.Add("name", "Name must contain letters or numbers.");
        else if (await db.Categories.AnyAsync(c => c.Name.ToLower() == name.ToLower() || c.Slug == slug))
            errors.Add("name", "A category with this name already exists.");
        if (errors.Any) return errors;

        var category = new Category { Name = name, Slug = slug };
        db.Categories.Add(category);
        audit.Record(new AuditRecord(
            AuditAreas.Products, "category.created", $"Created category {name}", "Category", category.Id.ToString(), name));
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return errors.Add("name", "A category with this name already exists.");
        }
        return new CategoryDto(category.Id, category.Name, category.Slug);
    }
}
