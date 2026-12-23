using MedicalDepot.Api.Common;
using MedicalDepot.Application.Purchasing;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Endpoints;

public static class PurchasingEndpoints
{
    public static IEndpointRouteBuilder MapPurchasing(this IEndpointRouteBuilder app)
    {
        var suppliers = app.MapGroup("/api/admin/suppliers").RequirePermission(Permissions.Purchasing);
        suppliers.MapGet("/", ListSuppliers);
        suppliers.MapPost("/", CreateSupplier);
        suppliers.MapPut("/{id:guid}", UpdateSupplier);
        return app;
    }

    // ---- suppliers ----

    private static async Task<IResult> ListSuppliers(ListSuppliers listSuppliers) =>
        (await listSuppliers.ExecuteAsync()).ToOk();

    private static async Task<IResult> CreateSupplier(SupplierRequest request, CreateSupplier createSupplier) =>
        (await createSupplier.ExecuteAsync(request)).ToCreated(supplier => $"/api/admin/suppliers/{supplier.Id}");

    private static async Task<IResult> UpdateSupplier(Guid id, SupplierRequest request, UpdateSupplier updateSupplier) =>
        (await updateSupplier.ExecuteAsync(id, request)).ToOk();
}
