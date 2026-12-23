using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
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

        var now = clock.GetUtcNow();
        var today = ExpiryRules.Today(clock);
        var errors = StockMovementWriter.Validate(request, product.TracksExpiry, today);
        if (errors.Any) return errors;

        // Lock the product row so concurrent movements for the same product are serialised:
        // the on-hand check below then always sees every committed movement.
        await using var transaction = await db.BeginTransactionAsync();
        await db.LockProductAsync(productId);
        // Tracking may have been switched between the read above and the lock.
        if (await db.Products.Where(p => p.Id == productId).Select(p => p.TracksExpiry).FirstAsync() != product.TracksExpiry)
            return Result<StockMovementDto>.Conflict("This product's expiry tracking just changed. Try again.");

        var added = await StockMovementWriter.AddAsync(
            db, audit, new StockProduct(productId, product.Name, product.TracksExpiry), request, user, now, errors);
        if (added is not var (movement, batch)) return errors; // disposing the transaction rolls back
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new StockMovementDto(movement.Id, movement.QuantityChange, movement.Reason, movement.Note, movement.CreatedBy, movement.CreatedAt, batch?.Id, batch?.LotNumber);
    }
}
