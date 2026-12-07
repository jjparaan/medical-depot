using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using MedicalDepot.Api.Settings;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Common;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Catalog;

public record CategoryRequest(string Name);

public record CategoryDto(Guid Id, string Name, string Slug);

public record ProductRequest(
    string Sku,
    string Name,
    string? GenericName,
    string? Manufacturer,
    string? Description,
    Guid? CategoryId,
    ProductType ProductType,
    decimal Price,
    decimal CostPrice,
    bool IsPrescriptionOnly,
    bool IsPublished,
    string? ImageUrl,
    int ReorderLevel);

public record AdminProductDto(
    Guid Id,
    string Sku,
    string Name,
    string Slug,
    string? GenericName,
    string? Manufacturer,
    string? Description,
    Guid CategoryId,
    string CategoryName,
    ProductType ProductType,
    decimal Price,
    decimal CostPrice,
    bool IsPrescriptionOnly,
    bool IsPublished,
    string? ImageUrl,
    int ReorderLevel,
    int StockOnHand,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public static class AdminCatalogEndpoints
{
    public static IEndpointRouteBuilder MapAdminCatalog(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin").RequirePermission(Permissions.Products);
        group.MapGet("/categories", ListCategories);
        group.MapPost("/categories", CreateCategory);
        group.MapGet("/products", ListProducts);
        group.MapGet("/products/{id:guid}", GetProduct);
        group.MapPost("/products", CreateProduct);
        group.MapPut("/products/{id:guid}", UpdateProduct);
        return app;
    }

    // ---- categories ----

    private static async Task<IResult> ListCategories(AppDbContext db) =>
        Results.Ok(await db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Slug))
            .ToListAsync());

    private static async Task<IResult> CreateCategory(CategoryRequest request, AppDbContext db)
    {
        var errors = new ValidationErrors();
        var name = request.Name?.Trim() ?? "";
        var slug = Slugger.From(name);
        if (name.Length == 0) errors.Add("name", "Name is required.");
        else if (name.Length > 100) errors.Add("name", "Name must be 100 characters or fewer.");
        else if (slug.Length == 0) errors.Add("name", "Name must contain letters or numbers.");
        else if (await db.Categories.AnyAsync(c => c.Name.ToLower() == name.ToLower() || c.Slug == slug))
            errors.Add("name", "A category with this name already exists.");
        if (errors.Any) return errors.ToResult();

        var category = new Category { Name = name, Slug = slug };
        db.Categories.Add(category);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return errors.Add("name", "A category with this name already exists.").ToResult();
        }
        return Results.Created($"/api/admin/categories/{category.Id}", new CategoryDto(category.Id, category.Name, category.Slug));
    }

    // ---- products ----

    private static async Task<IResult> ListProducts(
        AppDbContext db, SystemSettingsCache settings, string? search, Guid? categoryId, bool lowStockOnly = false, int page = 1, int? pageSize = null)
    {
        (page, var size) = Paging.Normalize(page, pageSize, settings.GetInt(SettingNames.AdminProductsPageSize));

        var query = db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = Like.Contains(search.Trim());
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern)
                || EF.Functions.ILike(p.Sku, pattern)
                || (p.GenericName != null && EF.Functions.ILike(p.GenericName, pattern)));
        }
        if (categoryId is { } category) query = query.Where(p => p.CategoryId == category);
        if (lowStockOnly)
            query = query.Where(p =>
                (db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0) <= p.ReorderLevel);

        var total = await query.CountAsync();
        var items = await ProjectAdmin(db,
                query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page - 1) * size).Take(size))
            .ToListAsync();
        return Results.Ok(new PagedResult<AdminProductDto>(items, total, page, size));
    }

    private static async Task<IResult> GetProduct(Guid id, AppDbContext db) =>
        await LoadAsync(db, id) is { } dto ? Results.Ok(dto) : Results.NotFound();

    private static async Task<IResult> CreateProduct(
        ProductRequest request, AppDbContext db, TimeProvider clock, SystemSettingsCache settings)
    {
        var errors = await ValidateAsync(request, db, existingId: null, settings.GetDecimal(SettingNames.ProductMaxRetailPrice));
        if (errors.Any) return errors.ToResult();

        var now = clock.GetUtcNow();
        var product = new Product { CreatedAt = now, UpdatedAt = now };
        Apply(product, request);

        // The slug is built from the name only (the SKU must never be public). A concurrent insert can still
        // win the same slug between the lookup and the save, so retry with a fresh lookup a few times.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            product.Slug = await NextSlugAsync(db, product.Name);
            db.Products.Add(product);
            try
            {
                await db.SaveChangesAsync();
                return Results.Created($"/api/admin/products/{product.Id}", await LoadAsync(db, product.Id));
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                db.Entry(product).State = EntityState.Detached;
                if (await db.Products.AnyAsync(p => p.Sku == product.Sku))
                    return errors.Add("sku", "SKU already exists.").ToResult();
            }
        }
        return errors.Add("name", "Could not create the product. Please try again.").ToResult();
    }

    private static async Task<string> NextSlugAsync(AppDbContext db, string name)
    {
        var baseSlug = Slugger.From(name);
        if (baseSlug.Length == 0) baseSlug = "product";
        var taken = await db.Products.AsNoTracking()
            .Where(p => p.Slug == baseSlug || p.Slug.StartsWith(baseSlug + "-"))
            .Select(p => p.Slug)
            .ToListAsync();
        return Slugger.Unique(name, taken.ToHashSet());
    }

    private static async Task<IResult> UpdateProduct(
        Guid id, ProductRequest request, AppDbContext db, TimeProvider clock, SystemSettingsCache settings)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null) return Results.NotFound();

        var errors = await ValidateAsync(request, db, existingId: id, settings.GetDecimal(SettingNames.ProductMaxRetailPrice));
        if (errors.Any) return errors.ToResult();

        Apply(product, request); // the slug is deliberately left untouched so public links keep working
        product.UpdatedAt = clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return errors.Add("sku", "SKU already exists.").ToResult();
        }

        return Results.Ok(await LoadAsync(db, id));
    }

    // ---- helpers ----

    /// <summary>True when the failure is a PostgreSQL unique-index violation (23505), e.g. lost a race against a concurrent insert.</summary>
    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static IQueryable<AdminProductDto> ProjectAdmin(AppDbContext db, IQueryable<Product> query) =>
        query.Select(p => new AdminProductDto(
            p.Id, p.Sku, p.Name, p.Slug, p.GenericName, p.Manufacturer, p.Description,
            p.CategoryId, p.Category!.Name, p.ProductType, p.Price, p.CostPrice,
            p.IsPrescriptionOnly, p.IsPublished, p.ImageUrl, p.ReorderLevel,
            db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            p.CreatedAt, p.UpdatedAt));

    private static Task<AdminProductDto?> LoadAsync(AppDbContext db, Guid id) =>
        ProjectAdmin(db, db.Products.AsNoTracking().Where(p => p.Id == id)).FirstOrDefaultAsync();

    private static void Apply(Product product, ProductRequest request)
    {
        product.Sku = request.Sku.Trim().ToUpperInvariant();
        product.Name = request.Name.Trim();
        product.GenericName = NullIfBlank(request.GenericName);
        product.Manufacturer = NullIfBlank(request.Manufacturer);
        product.Description = NullIfBlank(request.Description);
        product.CategoryId = request.CategoryId!.Value;
        product.ProductType = request.ProductType;
        product.Price = Math.Round(request.Price, 2);
        product.CostPrice = Math.Round(request.CostPrice, 2);
        product.IsPrescriptionOnly = request.IsPrescriptionOnly;
        product.IsPublished = request.IsPublished;
        product.ImageUrl = NullIfBlank(request.ImageUrl);
        product.ReorderLevel = request.ReorderLevel;
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static async Task<ValidationErrors> ValidateAsync(
        ProductRequest request, AppDbContext db, Guid? existingId, decimal maxPrice)
    {
        var errors = new ValidationErrors();

        var sku = request.Sku?.Trim().ToUpperInvariant() ?? "";
        if (sku.Length == 0) errors.Add("sku", "SKU is required.");
        else if (sku.Length > 50) errors.Add("sku", "SKU must be 50 characters or fewer.");
        else
        {
            var others = db.Products.Where(p => p.Sku == sku);
            if (existingId is { } self) others = others.Where(p => p.Id != self);
            if (await others.AnyAsync()) errors.Add("sku", "SKU already exists.");
        }

        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0) errors.Add("name", "Name is required.");
        else if (name.Length > 200) errors.Add("name", "Name must be 200 characters or fewer.");

        if (request.GenericName?.Length > 200) errors.Add("genericName", "Generic name must be 200 characters or fewer.");
        if (request.Manufacturer?.Length > 200) errors.Add("manufacturer", "Manufacturer must be 200 characters or fewer.");
        if (request.Description?.Length > 4000) errors.Add("description", "Description must be 4000 characters or fewer.");

        // The ceiling is the product_max_retail_price system setting; it applies to the cost price too.
        var maxText = maxPrice.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        if (request.Price < 0 || request.Price > maxPrice) errors.Add("price", $"Price must be between 0 and {maxText}.");
        if (request.CostPrice < 0 || request.CostPrice > maxPrice) errors.Add("costPrice", $"Cost price must be between 0 and {maxText}.");
        if (request.ReorderLevel < 0) errors.Add("reorderLevel", "Reorder level cannot be negative.");

        if (!Enum.IsDefined(request.ProductType)) errors.Add("productType", "Product type is invalid.");
        else if (request.IsPrescriptionOnly && request.ProductType != ProductType.Pharmacy)
            errors.Add("isPrescriptionOnly", "Only pharmacy products can be prescription-only.");

        if (!string.IsNullOrWhiteSpace(request.ImageUrl))
        {
            // https only: plain http images cause mixed-content warnings and let third-party hosts track public visitors.
            var valid = Uri.TryCreate(request.ImageUrl.Trim(), UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps;
            if (!valid) errors.Add("imageUrl", "Image URL must be a valid https URL.");
            else if (request.ImageUrl.Length > 500) errors.Add("imageUrl", "Image URL must be 500 characters or fewer.");
        }

        if (request.CategoryId is not { } categoryId || categoryId == Guid.Empty)
            errors.Add("categoryId", "Choose a category.");
        else if (!await db.Categories.AnyAsync(c => c.Id == categoryId))
            errors.Add("categoryId", "Category does not exist.");

        return errors;
    }
}
