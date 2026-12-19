using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Endpoints;

public static class StockEndpoints
{
    public static IEndpointRouteBuilder MapStock(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/products/{productId:guid}/stock-movements")
            .RequirePermission(Permissions.Products);
        group.MapGet("/", List);
        group.MapPost("/", Record);

        var batches = app.MapGroup("/api/admin/products/{productId:guid}/batches").RequirePermission(Permissions.Products);
        batches.MapGet("/", ListBatchesHandler);
        batches.MapPut("/{batchId:guid}", UpdateBatchHandler);
        return app;
    }

    private static async Task<IResult> List(Guid productId, ListStockMovements listStockMovements) =>
        (await listStockMovements.ExecuteAsync(productId)).ToOk();

    private static async Task<IResult> Record(
        Guid productId, StockMovementRequest request, ClaimsPrincipal user, RecordStockMovement recordStockMovement) =>
        (await recordStockMovement.ExecuteAsync(productId, request, user.ToCurrentUser()))
            .ToCreated(_ => $"/api/admin/products/{productId}/stock-movements");

    private static async Task<IResult> ListBatchesHandler(Guid productId, ListBatches listBatches) =>
        (await listBatches.ExecuteAsync(productId)).ToOk();

    private static async Task<IResult> UpdateBatchHandler(
        Guid productId, Guid batchId, BatchRequest request, ClaimsPrincipal user, UpdateBatch updateBatch) =>
        (await updateBatch.ExecuteAsync(productId, batchId, request, user.ToCurrentUser())).ToOk();
}
