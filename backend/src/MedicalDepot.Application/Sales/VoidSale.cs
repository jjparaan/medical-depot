using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record VoidSaleRequest(string? Reason);

/// <summary>Cancels a sale recorded by mistake: the stock goes back (Returned movements) and the sale drops out of every total.</summary>
public sealed class VoidSale(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public const int MaxReasonLength = 500;

    public async Task<Result<SaleDto>> ExecuteAsync(Guid saleId, VoidSaleRequest request, CurrentUser user)
    {
        var reason = request.Reason?.Trim() ?? "";
        var errors = new ValidationErrors();
        if (reason.Length == 0) errors.Add("reason", "Give a reason for voiding this sale.");
        else if (reason.Length > MaxReasonLength) errors.Add("reason", $"Reason must be {MaxReasonLength} characters or fewer.");
        if (errors.Any) return errors;

        var productIds = await db.SaleLines.Where(l => l.SaleId == saleId).Select(l => l.ProductId).Distinct().ToListAsync();
        if (productIds.Count == 0) return Result<SaleDto>.NotFound();

        await using var transaction = await db.BeginTransactionAsync();
        foreach (var productId in productIds.Order()) await db.LockProductAsync(productId);

        // Read the sale only after the locks, so a concurrent void has already committed and is seen as such.
        var sale = await db.Sales.Include(s => s.Lines).ThenInclude(l => l.Allocations).FirstOrDefaultAsync(s => s.Id == saleId);
        if (sale is null) return Result<SaleDto>.NotFound();
        if (sale.Status == SaleStatus.Voided) return Result<SaleDto>.Conflict("This sale is already voided.");

        var now = clock.GetUtcNow();
        var by = user.Name ?? user.Username ?? "unknown";
        var tracked = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.TracksExpiry);
        foreach (var line in sale.Lines)
        {
            var note = SaleNotes.Void(sale);
            if (!tracked[line.ProductId])
                db.StockMovements.Add(StockLedger.Entry(line.ProductId, line.Quantity, StockReason.Returned, note, by, now));
            else if (line.Allocations.Count > 0)
                foreach (var allocation in line.Allocations)
                    db.StockMovements.Add(StockLedger.Entry(line.ProductId, allocation.Quantity, StockReason.Returned, note, by, now, allocation.BatchId));
            else
            {
                // Sold before the product tracked expiry: the units come back to its opening batch.
                var opening = await StockLedger.GetOrCreateOpeningAsync(db, line.ProductId, now);
                db.StockMovements.Add(StockLedger.Entry(line.ProductId, line.Quantity, StockReason.Returned, note, by, now, opening.Id));
            }
        }
        sale.Status = SaleStatus.Voided;
        sale.VoidedAt = now;
        sale.VoidedBy = by;
        sale.VoidReason = reason;
        var inquiryCustomer = await SaleQueries.InquiryCustomerAsync(db, sale);
        var customer = inquiryCustomer ?? sale.CustomerName;
        // Without a customer name the source and amount say which sale it was.
        var what = customer is not null
            ? $"the sale to {customer}"
            : $"{SaleSources.Phrase(sale.Source)} of {AuditText.Money(sale.Lines.Sum(l => l.Quantity * l.UnitPrice))}";
        audit.Record(new AuditRecord(
            AuditAreas.Sales, "sale.voided", $"Voided {what}: {reason}", "Sale", sale.Id.ToString(), customer), user);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return SaleDto.From(sale, inquiryCustomer);
    }
}
