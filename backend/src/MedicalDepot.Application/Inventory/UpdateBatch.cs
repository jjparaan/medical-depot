using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>Edits a batch's lot number and expiry date (a past date is allowed: stock may already have expired).</summary>
public sealed class UpdateBatch(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IAuditLog audit)
{
    public async Task<Result<BatchDto>> ExecuteAsync(Guid productId, Guid batchId, BatchRequest request, CurrentUser user)
    {
        var productName = await db.Products.Where(p => p.Id == productId).Select(p => p.Name).FirstOrDefaultAsync();
        if (productName is null) return Result<BatchDto>.NotFound();

        // The product lock serialises this edit with receiving and other edits, so the lot check below is exact.
        await using var transaction = await db.BeginTransactionAsync();
        await db.LockProductAsync(productId);
        var batch = await db.StockBatches.FirstOrDefaultAsync(b => b.Id == batchId && b.ProductId == productId);
        if (batch is null) return Result<BatchDto>.NotFound();

        var errors = new ValidationErrors();
        var lot = request.LotNumber?.Trim() ?? "";
        var key = StockBatch.KeyOf(lot);
        if (lot.Length == 0) errors.Add("lotNumber", "Lot number is required.");
        else if (lot.Length > 50) errors.Add("lotNumber", "Lot number must be 50 characters or fewer.");
        else if (await db.StockBatches.AnyAsync(b => b.ProductId == productId && b.LotKey == key && b.Id != batchId))
            errors.Add("lotNumber", $"Lot {lot} already exists for this product.");
        if (request.ExpiryDate is not { } expiry) errors.Add("expiryDate", "Expiry date is required.");
        else if (expiry > ExpiryRules.Today(clock).AddYears(ExpiryRules.MaxYearsAhead))
            errors.Add("expiryDate", $"Expiry date must be within {ExpiryRules.MaxYearsAhead} years.");
        if (errors.Any) return errors;

        var changes = new ChangeSet()
            .Add("Lot number", batch.LotNumber, lot)
            .Add("Expiry date", batch.ExpiryDate?.ToString("yyyy-MM-dd"), request.ExpiryDate!.Value.ToString("yyyy-MM-dd"));
        batch.LotNumber = lot;
        batch.LotKey = key;
        batch.ExpiryDate = request.ExpiryDate;
        if (changes.Any)
            audit.Record(new AuditRecord(
                AuditAreas.Stock, "batch.updated", $"Edited batch {lot} of {productName}", "Product", productId.ToString(), productName, changes.ToList()), user);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return errors.Add("lotNumber", $"Lot {lot} already exists for this product."); // backstop: the product lock should prevent this
        }

        var quantity = await StockLedger.BatchOnHandAsync(db, batch.Id);
        await transaction.CommitAsync();
        var status = ExpiryRules.StatusOf(batch.ExpiryDate, ExpiryRules.Today(clock), settings.GetInt(SettingNames.ExpiryAlertDays));
        return new BatchDto(batch.Id, batch.LotNumber, batch.ExpiryDate, quantity, status);
    }
}
