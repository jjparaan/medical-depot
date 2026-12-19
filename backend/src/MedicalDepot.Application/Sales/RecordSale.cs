using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record SaleLineRequest(Guid InquiryItemId, int Quantity, decimal UnitPrice);

public record RecordSaleRequest(List<SaleLineRequest>? Lines);

/// <summary>
/// Records that an inquiry became a sale: one Sold movement per line, the sale itself and the inquiry closed, all in one
/// transaction. Not enough stock for any line fails the whole sale.
/// </summary>
public sealed class RecordSale(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public const int MaxQuantity = 999;
    public const decimal MaxUnitPrice = 9_999_999.99m;
    private const string AlreadySold = "This inquiry is already sold.";

    public async Task<Result<SaleDto>> ExecuteAsync(Guid inquiryId, RecordSaleRequest request, CurrentUser user)
    {
        var inquiry = await db.Inquiries.Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == inquiryId);
        if (inquiry is null) return Result<SaleDto>.NotFound();

        var errors = new ValidationErrors();
        var requested = request.Lines ?? [];
        var seen = new HashSet<Guid>();
        var chosen = new List<(InquiryItem Item, int Quantity, decimal UnitPrice)>();
        for (var i = 0; i < requested.Count; i++)
        {
            var line = requested[i];
            var item = inquiry.Items.FirstOrDefault(x => x.Id == line.InquiryItemId);
            if (item is null) { errors.Add($"lines[{i}].inquiryItemId", "This item is not on the inquiry."); continue; }
            if (!seen.Add(item.Id)) { errors.Add($"lines[{i}].inquiryItemId", "This item is listed twice."); continue; }
            if (line.Quantity is < 0 or > MaxQuantity)
                errors.Add($"lines[{i}].quantity", $"Quantity must be a whole number from 0 to {MaxQuantity}.");
            if (line.UnitPrice < 0 || line.UnitPrice > MaxUnitPrice || decimal.Round(line.UnitPrice, 2) != line.UnitPrice)
                errors.Add($"lines[{i}].unitPrice", "Unit price must be 0 or more, with at most two decimals.");
            if (line.Quantity > 0) chosen.Add((item, line.Quantity, line.UnitPrice));
        }
        if (!errors.Any && chosen.Count == 0) errors.Add("lines", "Select at least one item that was sold.");
        if (errors.Any) return errors;

        await using var transaction = await db.BeginTransactionAsync();

        // Lock order everywhere: the inquiry row first (so a status change cannot interleave with the sale), then every
        // product in ascending id order (so two sales can never wait on each other).
        await db.LockInquiryAsync(inquiryId);
        var productIds = chosen.Select(c => c.Item.ProductId).Distinct().Order().ToList();
        foreach (var productId in productIds) await db.LockProductAsync(productId);

        // Checked after the locks: a concurrent sale of this inquiry has committed (or not started) by now.
        if (await db.Sales.AnyAsync(s => s.InquiryId == inquiryId && s.Status == SaleStatus.Completed))
            return Result<SaleDto>.Conflict(AlreadySold);

        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var today = ExpiryRules.Today(clock);
        var slicesByItem = new Dictionary<Guid, List<BatchSlice>>();
        foreach (var group in chosen.GroupBy(c => c.Item.ProductId))
        {
            var product = products[group.Key];
            if (product.TracksExpiry)
            {
                // Lines of one product share the pool, so two lines for the same product cannot both take the last units.
                var pool = await BatchAllocator.PoolAsync(db, group.Key, today);
                var available = pool.Available;
                foreach (var line in group)
                {
                    var slices = pool.Take(line.Quantity);
                    if (slices is null)
                        return Result<SaleDto>.Conflict($"Not enough unexpired stock for {product.Name}. Available: {available}.");
                    slicesByItem[line.Item.Id] = slices;
                }
            }
            else
            {
                var onHand = await StockLedger.OnHandAsync(db, group.Key);
                if (onHand < group.Sum(c => c.Quantity))
                    return Result<SaleDto>.Conflict($"Not enough stock for {product.Name}. On hand: {onHand}.");
            }
        }

        var now = clock.GetUtcNow();
        var by = user.Name ?? user.Username ?? "unknown";
        var sale = new Sale { InquiryId = inquiry.Id, Status = SaleStatus.Completed, SoldAt = now, SoldBy = by };
        foreach (var (item, quantity, unitPrice) in chosen)
        {
            var saleLine = new SaleLine
            {
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                Quantity = quantity,
                UnitPrice = unitPrice,
                UnitCost = products[item.ProductId].CostPrice,
            };
            sale.Lines.Add(saleLine);
            if (slicesByItem.TryGetValue(item.Id, out var itemSlices))
                foreach (var slice in itemSlices)
                {
                    saleLine.Allocations.Add(new SaleLineAllocation { BatchId = slice.BatchId, Quantity = slice.Quantity });
                    db.StockMovements.Add(StockLedger.Entry(item.ProductId, -slice.Quantity, StockReason.Sold, SaleNotes.Sold(inquiry.Id), by, now, slice.BatchId));
                }
            else
                db.StockMovements.Add(StockLedger.Entry(item.ProductId, -quantity, StockReason.Sold, SaleNotes.Sold(inquiry.Id), by, now));
        }
        db.Sales.Add(sale);
        audit.Record(new AuditRecord(
            AuditAreas.Sales, "sale.recorded",
            $"Recorded a sale of {AuditText.Money(chosen.Sum(c => c.Quantity * c.UnitPrice))} to {inquiry.CustomerName}",
            "Sale", sale.Id.ToString(), inquiry.CustomerName), user);
        // The inquiry was read before the lock; a status change that committed in between must not leave it open, so the
        // UPDATE is always written even when the tracked value already says Closed.
        inquiry.Status = InquiryStatus.Closed;
        db.Entry(inquiry).Property(i => i.Status).IsModified = true;
        // A closed inquiry has no follow-up. Same reasoning as above: written even if the value read before the lock was
        // already null, because a follow-up set between the read and the lock must not survive the sale.
        inquiry.FollowUpOn = null;
        db.Entry(inquiry).Property(i => i.FollowUpOn).IsModified = true;

        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex)) { return Result<SaleDto>.Conflict(AlreadySold); }
        await transaction.CommitAsync();

        return SaleDto.From(sale);
    }
}
