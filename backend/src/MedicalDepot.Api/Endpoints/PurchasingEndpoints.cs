using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Purchasing;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Purchasing;

namespace MedicalDepot.Api.Endpoints;

public static class PurchasingEndpoints
{
    public static IEndpointRouteBuilder MapPurchasing(this IEndpointRouteBuilder app)
    {
        var suppliers = app.MapGroup("/api/admin/suppliers").RequirePermission(Permissions.Purchasing);
        suppliers.MapGet("/", ListSuppliers);
        suppliers.MapPost("/", CreateSupplier);
        suppliers.MapPut("/{id:guid}", UpdateSupplier);

        var orders = app.MapGroup("/api/admin/purchase-orders").RequirePermission(Permissions.Purchasing);
        orders.MapGet("/", ListOrders);
        orders.MapGet("/product-options", ProductOptions);
        orders.MapGet("/{id:guid}", GetOrder);
        orders.MapPost("/", CreateOrder);
        orders.MapPut("/{id:guid}", UpdateOrder);
        orders.MapPost("/{id:guid}/order", MarkOrdered);
        orders.MapPost("/{id:guid}/cancel", CancelOrder);
        orders.MapPost("/{id:guid}/close", CloseOrder);
        orders.MapPost("/{id:guid}/receipts", ReceiveOrder);
        return app;
    }

    // ---- suppliers ----

    private static async Task<IResult> ListSuppliers(ListSuppliers listSuppliers) =>
        (await listSuppliers.ExecuteAsync()).ToOk();

    private static async Task<IResult> CreateSupplier(SupplierRequest request, CreateSupplier createSupplier) =>
        (await createSupplier.ExecuteAsync(request)).ToCreated(supplier => $"/api/admin/suppliers/{supplier.Id}");

    private static async Task<IResult> UpdateSupplier(Guid id, SupplierRequest request, UpdateSupplier updateSupplier) =>
        (await updateSupplier.ExecuteAsync(id, request)).ToOk();

    // ---- purchase orders ----

    private static async Task<IResult> ListOrders(
        ListPurchaseOrders listPurchaseOrders, PurchaseOrderStatus? status, string? search, int page = 1, int pageSize = 20,
        string? sort = null, string? dir = null) =>
        (await listPurchaseOrders.ExecuteAsync(new PurchaseOrderQuery(status, search, page, pageSize, sort, dir))).ToOk();

    private static async Task<IResult> ProductOptions(ListProductOptions listProductOptions, string? search) =>
        (await listProductOptions.ExecuteAsync(search)).ToOk();

    private static async Task<IResult> GetOrder(Guid id, GetPurchaseOrder getPurchaseOrder) =>
        (await getPurchaseOrder.ExecuteAsync(id)).ToOk();

    private static async Task<IResult> CreateOrder(PurchaseOrderRequest request, ClaimsPrincipal user, SavePurchaseOrder savePurchaseOrder) =>
        (await savePurchaseOrder.ExecuteAsync(null, request, user.ToCurrentUser()))
            .ToCreated(order => $"/api/admin/purchase-orders/{order.Id}");

    private static async Task<IResult> UpdateOrder(
        Guid id, PurchaseOrderRequest request, ClaimsPrincipal user, SavePurchaseOrder savePurchaseOrder) =>
        (await savePurchaseOrder.ExecuteAsync(id, request, user.ToCurrentUser())).ToOk();

    private static async Task<IResult> MarkOrdered(Guid id, ChangePurchaseOrderStatus change) =>
        (await change.ExecuteAsync(id, PurchaseOrderAction.Order)).ToOk();

    private static async Task<IResult> CancelOrder(Guid id, ChangePurchaseOrderStatus change) =>
        (await change.ExecuteAsync(id, PurchaseOrderAction.Cancel)).ToOk();

    private static async Task<IResult> CloseOrder(Guid id, ChangePurchaseOrderStatus change) =>
        (await change.ExecuteAsync(id, PurchaseOrderAction.Close)).ToOk();

    private static async Task<IResult> ReceiveOrder(
        Guid id, ReceivePurchaseOrderRequest request, ClaimsPrincipal user, ReceivePurchaseOrder receivePurchaseOrder) =>
        (await receivePurchaseOrder.ExecuteAsync(id, request, user.ToCurrentUser())).ToOk();
}
