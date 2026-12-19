using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

public record StockMovementRequest(
    int QuantityChange, StockReason Reason, string? Note, Guid? BatchId = null, string? LotNumber = null, DateOnly? ExpiryDate = null);

/// <summary>
/// Adds a line to a product's stock ledger. The sign must suit the reason, and stock on hand may never go below zero.
/// </summary>
public sealed class RecordStockMovement(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public async Task<Result<StockMovementDto>> ExecuteAsync(Guid productId, StockMovementRequest request, CurrentUser user)
    {
        var errors = Validate(request);
        if (errors.Any) return errors;
        var productName = await db.Products.Where(p => p.Id == productId).Select(p => p.Name).FirstOrDefaultAsync();
        if (productName is null) return Result<StockMovementDto>.NotFound();

        // Lock the product row so concurrent movements for the same product are serialised:
        // the on-hand check below then always sees every committed movement.
        await using var transaction = await db.BeginTransactionAsync();
        await db.LockProductAsync(productId);

        var onHand = await StockLedger.OnHandAsync(db, productId);
        if (onHand + request.QuantityChange < 0)
            return errors.Add("quantityChange", $"Not enough stock. On hand: {onHand}."); // disposing the transaction rolls back

        var movement = StockLedger.Entry(
            productId, request.QuantityChange, request.Reason, request.Note, user.Name ?? user.Username ?? "unknown", clock.GetUtcNow());
        db.StockMovements.Add(movement);
        audit.Record(new AuditRecord(
            AuditAreas.Stock, "stock.moved",
            $"{request.Reason}: {(request.QuantityChange > 0 ? "+" : "")}{request.QuantityChange} × {productName}",
            "Product", productId.ToString(), productName,
            new ChangeSet().Add("Stock on hand", onHand, onHand + request.QuantityChange).ToList()), user);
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
        else if (StockLedger.SignError(request.Reason, request.QuantityChange) is { } signError)
            errors.Add("quantityChange", signError);

        if (request.Note?.Length > 500)
            errors.Add("note", "Note must be 500 characters or fewer.");

        return errors;
    }
}
