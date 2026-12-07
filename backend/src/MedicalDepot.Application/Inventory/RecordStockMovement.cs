using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

public record StockMovementRequest(int QuantityChange, StockReason Reason, string? Note);

/// <summary>
/// Adds a line to a product's stock ledger. The sign must suit the reason, and stock on hand may never go below zero.
/// </summary>
public sealed class RecordStockMovement(IAppDbContext db, TimeProvider clock)
{
    public async Task<Result<StockMovementDto>> ExecuteAsync(Guid productId, StockMovementRequest request, CurrentUser user)
    {
        var errors = Validate(request);
        if (errors.Any) return errors;
        if (!await db.Products.AnyAsync(p => p.Id == productId)) return Result<StockMovementDto>.NotFound();

        // Lock the product row so concurrent movements for the same product are serialised:
        // the on-hand check below then always sees every committed movement.
        await using var transaction = await db.BeginTransactionAsync();
        await db.LockProductAsync(productId);

        var onHand = await db.StockMovements
            .Where(m => m.ProductId == productId)
            .SumAsync(m => (int?)m.QuantityChange) ?? 0;
        if (onHand + request.QuantityChange < 0)
            return errors.Add("quantityChange", $"Not enough stock. On hand: {onHand}."); // disposing the transaction rolls back

        var movement = new StockMovement
        {
            ProductId = productId,
            QuantityChange = request.QuantityChange,
            Reason = request.Reason,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            CreatedBy = user.Name ?? user.Username ?? "unknown",
            CreatedAt = clock.GetUtcNow(),
        };
        db.StockMovements.Add(movement);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new StockMovementDto(movement.Id, movement.QuantityChange, movement.Reason, movement.Note, movement.CreatedBy, movement.CreatedAt);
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
