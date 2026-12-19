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
        var product = await db.Products.Where(p => p.Id == productId).Select(p => new { p.Name, p.TracksExpiry }).FirstOrDefaultAsync();
        if (product is null) return Result<StockMovementDto>.NotFound();
        var productName = product.Name;

        var now = clock.GetUtcNow();
        var today = ExpiryRules.Today(clock);
        var errors = Validate(request, product.TracksExpiry, today);
        if (errors.Any) return errors;

        // Lock the product row so concurrent movements for the same product are serialised:
        // the on-hand check below then always sees every committed movement.
        await using var transaction = await db.BeginTransactionAsync();
        await db.LockProductAsync(productId);
        // Tracking may have been switched between the read above and the lock.
        if (await db.Products.Where(p => p.Id == productId).Select(p => p.TracksExpiry).FirstAsync() != product.TracksExpiry)
            return Result<StockMovementDto>.Conflict("This product's expiry tracking just changed. Try again.");

        StockBatch? batch = null;
        if (product.TracksExpiry)
        {
            if (request.Reason == StockReason.Received)
            {
                var lot = request.LotNumber!.Trim();
                var key = StockBatch.KeyOf(lot);
                batch = await db.StockBatches.FirstOrDefaultAsync(b => b.ProductId == productId && b.LotKey == key);
                if (batch is null)
                {
                    batch = new StockBatch { ProductId = productId, LotNumber = lot, LotKey = key, ExpiryDate = request.ExpiryDate, CreatedAt = now };
                    db.StockBatches.Add(batch);
                }
                else if (batch.ExpiryDate != request.ExpiryDate)
                {
                    return errors.Add("expiryDate", batch.ExpiryDate is { } existing
                        ? $"Lot {batch.LotNumber} already expires on {existing:yyyy-MM-dd}."
                        : $"Lot {batch.LotNumber} has no expiry date yet. Edit the batch to give it one.");
                }
            }
            else
            {
                batch = await db.StockBatches.FirstOrDefaultAsync(b => b.Id == request.BatchId && b.ProductId == productId);
                if (batch is null) return errors.Add("batchId", "Batch not found for this product.");
                var inBatch = await StockLedger.BatchOnHandAsync(db, batch.Id);
                if (inBatch + request.QuantityChange < 0)
                    return errors.Add("quantityChange", $"Not enough stock in this batch. In batch: {inBatch}.");
            }
        }

        var onHand = await StockLedger.OnHandAsync(db, productId);
        if (onHand + request.QuantityChange < 0)
            return errors.Add("quantityChange", $"Not enough stock. On hand: {onHand}."); // disposing the transaction rolls back

        var movement = StockLedger.Entry(
            productId, request.QuantityChange, request.Reason, request.Note, user.Name ?? user.Username ?? "unknown", now, batch?.Id);
        db.StockMovements.Add(movement);
        var lotText = batch is null ? "" : $" (lot {batch.LotNumber})";
        audit.Record(new AuditRecord(
            AuditAreas.Stock, "stock.moved",
            $"{request.Reason}: {(request.QuantityChange > 0 ? "+" : "")}{request.QuantityChange} × {productName}{lotText}",
            "Product", productId.ToString(), productName,
            new ChangeSet().Add("Stock on hand", onHand, onHand + request.QuantityChange).ToList()), user);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new StockMovementDto(movement.Id, movement.QuantityChange, movement.Reason, movement.Note, movement.CreatedBy, movement.CreatedAt, batch?.Id, batch?.LotNumber);
    }

    private static ValidationErrors Validate(StockMovementRequest request, bool tracks, DateOnly today)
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

        if (!tracks)
        {
            if (request.BatchId is not null || !string.IsNullOrWhiteSpace(request.LotNumber) || request.ExpiryDate is not null)
                errors.Add("batchId", "This product does not track expiry.");
        }
        else if (request.Reason == StockReason.Received)
        {
            var lot = request.LotNumber?.Trim() ?? "";
            if (lot.Length == 0) errors.Add("lotNumber", "Lot number is required.");
            else if (lot.Length > 50) errors.Add("lotNumber", "Lot number must be 50 characters or fewer.");
            if (request.ExpiryDate is not { } expiry) errors.Add("expiryDate", "Expiry date is required.");
            else if (expiry < today) errors.Add("expiryDate", "Expiry date must be today or later.");
            else if (expiry > today.AddYears(ExpiryRules.MaxYearsAhead)) errors.Add("expiryDate", $"Expiry date must be within {ExpiryRules.MaxYearsAhead} years.");
        }
        else if (request.BatchId is null)
        {
            errors.Add("batchId", "Choose a batch.");
        }

        return errors;
    }
}
