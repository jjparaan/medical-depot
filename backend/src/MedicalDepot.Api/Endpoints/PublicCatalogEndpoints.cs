using MedicalDepot.Api.Common;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Domain.Catalog;

namespace MedicalDepot.Api.Endpoints;

public static class PublicCatalogEndpoints
{
    public static IEndpointRouteBuilder MapPublicCatalog(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/catalog").AllowAnonymous();
        group.MapGet("/categories", ListCategories);
        group.MapGet("/products", ListProducts);
        group.MapGet("/products/{slug}", GetProduct);
        group.MapGet("/products/{id:guid}/photo", GetPhoto);
        return app;
    }

    private static async Task<IResult> ListCategories(ListPublicCategories listPublicCategories) =>
        (await listPublicCategories.ExecuteAsync()).ToOk();

    private static async Task<IResult> ListProducts(
        ListPublicProducts listPublicProducts, string? search, Guid? categoryId, ProductType? type, int page = 1, int? pageSize = null) =>
        (await listPublicProducts.ExecuteAsync(new PublicProductQuery(search, categoryId, type, page, pageSize))).ToOk();

    private static async Task<IResult> GetProduct(string slug, GetPublicProduct getPublicProduct) =>
        (await getPublicProduct.ExecuteAsync(slug)).ToOk();

    // An address that carries the photo's version (?v=) always returns the same picture and may be cached for good.
    // Without one the picture can change, so it must be asked for again.
    private static async Task<IResult> GetPhoto(Guid id, string? v, HttpResponse response, GetProductPhoto getProductPhoto) =>
        (await getProductPhoto.ExecuteAsync(id)).ToHttp(photo =>
        {
            response.Headers.CacheControl = string.IsNullOrEmpty(v) ? "no-cache" : "public, max-age=31536000, immutable";
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.Bytes(photo.Content, photo.ContentType);
        });
}
