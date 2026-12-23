using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>What a movement needs to know of its product, as read under the product lock.</summary>
internal sealed record StockProduct(Guid Id, string Name, bool TracksExpiry);

/// <summary>A movement added to the unit of work, with its batch when the product tracks expiry.</summary>
internal sealed record AddedMovement(StockMovement Movement, StockBatch? Batch);

/// <summary>
/// The rules and writes of one stock movement, shared by a manual movement and the receipt of a purchase order. Errors are
/// keyed by the fields of <see cref="StockMovementRequest"/>.
/// </summary>
internal static class StockMovementWriter
{
    /// <summary>The checks that need only the request, the product's expiry tracking and today's date.</summary>
    public static ValidationErrors Validate(StockMovementRequest request, bool tracks, DateOnly today)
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

    /// <summary>
    /// Adds the movement, a new batch if one is needed, and the audit entry; the caller saves. Null when stock or the lot does
    /// not allow it, with the reason in <paramref name="errors"/>. Call it with a request that passed <see cref="Validate"/>,
    /// inside a transaction that holds the product lock, and at most once per product before saving: balances and lots are read
    /// from the database.
    /// </summary>
    public static async Task<AddedMovement?> AddAsync(
        IAppDbContext db, IAuditLog audit, StockProduct product, StockMovementRequest request, CurrentUser user, DateTimeOffset now,
        ValidationErrors errors)
    {
        StockBatch? batch = null;
        if (product.TracksExpiry)
        {
            if (request.Reason == StockReason.Received)
            {
                var lot = request.LotNumber!.Trim();
                var key = StockBatch.KeyOf(lot);
                batch = await db.StockBatches.FirstOrDefaultAsync(b => b.ProductId == product.Id && b.LotKey == key);
                if (batch is null)
                {
                    batch = new StockBatch { ProductId = product.Id, LotNumber = lot, LotKey = key, ExpiryDate = request.ExpiryDate, CreatedAt = now };
                    db.StockBatches.Add(batch);
                }
                else if (batch.ExpiryDate != request.ExpiryDate)
                {
                    errors.Add("expiryDate", batch.ExpiryDate is { } existing
                        ? $"Lot {batch.LotNumber} already expires on {existing:yyyy-MM-dd}."
                        : $"Lot {batch.LotNumber} has no expiry date yet. Edit the batch to give it one.");
                    return null;
                }
            }
            else
            {
                batch = await db.StockBatches.FirstOrDefaultAsync(b => b.Id == request.BatchId && b.ProductId == product.Id);
                if (batch is null)
                {
                    errors.Add("batchId", "Batch not found for this product.");
                    return null;
                }
                var inBatch = await StockLedger.BatchOnHandAsync(db, batch.Id);
                if (inBatch + request.QuantityChange < 0)
                {
                    errors.Add("quantityChange", $"Not enough stock in this batch. In batch: {inBatch}.");
                    return null;
                }
            }
        }

        var onHand = await StockLedger.OnHandAsync(db, product.Id);
        if (onHand + request.QuantityChange < 0)
        {
            errors.Add("quantityChange", $"Not enough stock. On hand: {onHand}.");
            return null;
        }

        var movement = StockLedger.Entry(
            product.Id, request.QuantityChange, request.Reason, request.Note, user.Name ?? user.Username ?? "unknown", now, batch?.Id);
        db.StockMovements.Add(movement);
        var lotText = batch is null ? "" : $" (lot {batch.LotNumber})";
        audit.Record(new AuditRecord(
            AuditAreas.Stock, "stock.moved",
            $"{request.Reason}: {(request.QuantityChange > 0 ? "+" : "")}{request.QuantityChange} × {product.Name}{lotText}",
            "Product", product.Id.ToString(), product.Name,
            new ChangeSet().Add("Stock on hand", onHand, onHand + request.QuantityChange).ToList()), user);
        return new AddedMovement(movement, batch);
    }
}
