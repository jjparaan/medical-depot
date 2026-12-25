using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Endpoints;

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
        group.MapPut("/products/{id:guid}/photo", SetPhoto);
        group.MapDelete("/products/{id:guid}/photo", RemovePhoto);
        return app;
    }

    // ---- categories ----

    private static async Task<IResult> ListCategories(ListCategories listCategories) =>
        (await listCategories.ExecuteAsync()).ToOk();

    private static async Task<IResult> CreateCategory(CategoryRequest request, CreateCategory createCategory) =>
        (await createCategory.ExecuteAsync(request)).ToCreated(category => $"/api/admin/categories/{category.Id}");

    // ---- products ----

    private static async Task<IResult> ListProducts(
        ListProducts listProducts, string? search, Guid? categoryId, bool lowStockOnly = false, int page = 1, int? pageSize = null, string? expiry = null,
        string? sort = null, string? dir = null) =>
        (await listProducts.ExecuteAsync(new AdminProductQuery(search, categoryId, lowStockOnly, page, pageSize, expiry, sort, dir))).ToOk();

    private static async Task<IResult> GetProduct(Guid id, GetProduct getProduct) =>
        (await getProduct.ExecuteAsync(id)).ToOk();

    private static async Task<IResult> CreateProduct(ProductRequest request, CreateProduct createProduct) =>
        (await createProduct.ExecuteAsync(request)).ToCreated(product => $"/api/admin/products/{product.Id}");

    private static async Task<IResult> UpdateProduct(Guid id, ProductRequest request, ClaimsPrincipal user, UpdateProduct updateProduct) =>
        (await updateProduct.ExecuteAsync(id, request, user.ToCurrentUser())).ToOk();

    // ---- photos ----

    /// <summary>The request body is the picture itself. At most one byte over the limit is ever read into memory.</summary>
    private static async Task<IResult> SetPhoto(Guid id, HttpRequest request, ClaimsPrincipal user, SetProductPhoto setProductPhoto)
    {
        if (request.ContentLength > PhotoFormat.MaxBytes) return PhotoFormat.TooLarge().ToProblem();

        var buffer = new byte[PhotoFormat.MaxBytes + 1];
        var length = await request.Body.ReadAtLeastAsync(
            buffer, buffer.Length, throwOnEndOfStream: false, request.HttpContext.RequestAborted);
        return (await setProductPhoto.ExecuteAsync(id, buffer[..length], user.ToCurrentUser())).ToOk();
    }

    private static async Task<IResult> RemovePhoto(Guid id, ClaimsPrincipal user, RemoveProductPhoto removeProductPhoto) =>
        (await removeProductPhoto.ExecuteAsync(id, user.ToCurrentUser())).ToOk();
}
