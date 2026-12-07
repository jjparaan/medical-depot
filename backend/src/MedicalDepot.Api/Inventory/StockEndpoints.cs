using System.Security.Claims;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using MedicalDepot.Api.Settings;
using Microsoft.EntityFrameworkCore;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Endpoints;

public record StockMovementRequest(int QuantityChange, StockReason Reason, string? Note);

public record StockMovementDto(
    Guid Id, int QuantityChange, StockReason Reason, string? Note, string CreatedBy, DateTimeOffset CreatedAt);

public static class StockEndpoints
{
    public static IEndpointRouteBuilder MapStock(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/products/{productId:guid}/stock-movements")
            .RequirePermission(Permissions.Products);
        group.MapGet("/", List);
        group.MapPost("/", Record);
        return app;
    }

    private static async Task<IResult> List(Guid productId, AppDbContext db, SystemSettingsCache settings)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId)) return Results.NotFound();

        var movements = await db.StockMovements.AsNoTracking()
            .Where(m => m.ProductId == productId)
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Take(settings.GetInt(SettingNames.StockHistoryRows))
            .Select(m => new StockMovementDto(m.Id, m.QuantityChange, m.Reason, m.Note, m.CreatedBy, m.CreatedAt))
            .ToListAsync();
        return Results.Ok(movements);
    }

    private static async Task<IResult> Record(
        Guid productId, StockMovementRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock)
    {
        var errors = Validate(request);
        if (errors.Any) return errors.ToResult();
        if (!await db.Products.AnyAsync(p => p.Id == productId)) return Results.NotFound();

        // Lock the product row so concurrent movements for the same product are serialised:
        // the on-hand check below then always sees every committed movement.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"Products\" WHERE \"Id\" = {productId} FOR UPDATE");

        var onHand = await db.StockMovements
            .Where(m => m.ProductId == productId)
            .SumAsync(m => (int?)m.QuantityChange) ?? 0;
        if (onHand + request.QuantityChange < 0)
            return errors.Add("quantityChange", $"Not enough stock. On hand: {onHand}.").ToResult(); // disposing the transaction rolls back

        var movement = new StockMovement
        {
            ProductId = productId,
            QuantityChange = request.QuantityChange,
            Reason = request.Reason,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            CreatedBy = user.FindFirstValue("name") ?? user.FindFirstValue("username") ?? "unknown",
            CreatedAt = clock.GetUtcNow(),
        };
        db.StockMovements.Add(movement);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Results.Created(
            $"/api/admin/products/{productId}/stock-movements",
            new StockMovementDto(movement.Id, movement.QuantityChange, movement.Reason, movement.Note, movement.CreatedBy, movement.CreatedAt));
    }

    private static ValidationErrors Validate(StockMovementRequest request)
    {
        var errors = new ValidationErrors();

        if (!Enum.IsDefined(request.Reason))
            errors.Add("reason", "Reason is invalid.");

        if (request.QuantityChange == 0)
            errors.Add("quantityChange", "Quantity change cannot be zero.");
        else if (request.Reason is StockReason.Received or StockReason.Returned && request.QuantityChange < 0)
            errors.Add("quantityChange", $"{request.Reason} must be a positive quantity.");
        else if (request.Reason is StockReason.Sold or StockReason.Damaged or StockReason.Expired && request.QuantityChange > 0)
            errors.Add("quantityChange", $"{request.Reason} must be a negative quantity.");

        if (request.Note?.Length > 500)
            errors.Add("note", "Note must be 500 characters or fewer.");

        return errors;
    }
}
