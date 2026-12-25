using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record SaleLineRequest(Guid InquiryItemId, int Quantity, decimal UnitPrice);

public record RecordSaleRequest(
    List<SaleLineRequest>? Lines, DiscountRequest? Discount = null, string? InvoiceNumber = null,
    string? PaymentMethod = null, string? PaymentReference = null);

/// <summary>
/// Records that an inquiry became a sale: one Sold movement per line, the sale itself and the inquiry closed, all in one
/// transaction. Not enough stock for any line fails the whole sale.
/// </summary>
public sealed class RecordSale(IAppDbContext db, TimeProvider clock, IAuditLog audit, ISystemSettings settings)
{
    private const string AlreadySold = "This inquiry is already sold.";

    public async Task<Result<SaleDto>> ExecuteAsync(Guid inquiryId, RecordSaleRequest request, CurrentUser user)
    {
        var inquiry = await db.Inquiries.Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == inquiryId);
        if (inquiry is null) return Result<SaleDto>.NotFound();

        var errors = new ValidationErrors();
        var requested = request.Lines ?? [];
        var seen = new HashSet<Guid>();
        var chosen = new List<SaleItem>();
        for (var i = 0; i < requested.Count; i++)
        {
            var line = requested[i];
            var item = inquiry.Items.FirstOrDefault(x => x.Id == line.InquiryItemId);
            if (item is null) { errors.Add($"lines[{i}].inquiryItemId", "This item is not on the inquiry."); continue; }
            if (!seen.Add(item.Id)) { errors.Add($"lines[{i}].inquiryItemId", "This item is listed twice."); continue; }
            if (line.Quantity is < 0 or > SaleWriter.MaxQuantity)
                errors.Add($"lines[{i}].quantity", $"Quantity must be a whole number from 0 to {SaleWriter.MaxQuantity}.");
            if (!SaleWriter.IsValidUnitPrice(line.UnitPrice))
                errors.Add($"lines[{i}].unitPrice", SaleWriter.UnitPriceMessage);
            if (line.Quantity > 0) chosen.Add(new SaleItem(item.ProductId, item.ProductName, line.Quantity, line.UnitPrice));
        }
        if (!errors.Any && chosen.Count == 0) errors.Add("lines", "Select at least one item that was sold.");
        var (method, reference) = SalePayment.Read(request.PaymentMethod, request.PaymentReference, errors);

        var sale = new Sale
        {
            InquiryId = inquiry.Id,
            Source = SaleSource.Inquiry,
            PaymentMethod = method,
            PaymentReference = reference,
            SoldBy = user.Name ?? user.Username ?? "unknown",
        };
        var vatRegistered = SaleDiscount.VatRegistered(settings);
        List<Guid> sold = errors.Any ? [] : chosen.Select(c => c.ProductId).ToList();
        await SaleDiscount.ApplyAsync(db, sale, request.Discount, request.InvoiceNumber, sold, vatRegistered, errors);
        if (errors.Any) return errors;

        await using var transaction = await db.BeginTransactionAsync();

        // Lock order everywhere: the inquiry row first (so a status change cannot interleave with the sale), then every
        // product in ascending id order (so two sales can never wait on each other).
        await db.LockInquiryAsync(inquiryId);
        await SaleWriter.LockProductsAsync(db, chosen);

        // Checked after the locks: a concurrent sale of this inquiry has committed (or not started) by now.
        if (await db.Sales.AnyAsync(s => s.InquiryId == inquiryId && s.Status == SaleStatus.Completed))
            return Result<SaleDto>.Conflict(AlreadySold);

        sale.SoldAt = clock.GetUtcNow();
        if (await SaleWriter.AddAsync(db, sale, chosen, ExpiryRules.Today(clock), vatRegistered, errors) is { } shortage)
            return Result<SaleDto>.Conflict(shortage);
        if (errors.Any) return errors;

        audit.Record(new AuditRecord(
            AuditAreas.Sales, "sale.recorded",
            $"Recorded a sale of {AuditText.Money(sale.Lines.Sum(l => l.Net))} to {inquiry.CustomerName}{SaleDiscount.AuditPhrase(sale.DiscountType)}",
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

        return SaleDto.From(sale, inquiry.CustomerName);
    }
}
