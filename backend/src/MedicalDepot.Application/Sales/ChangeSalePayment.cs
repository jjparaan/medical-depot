using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record SalePaymentRequest(string? PaymentMethod, string? PaymentReference);

/// <summary>Corrects how a sale was paid, or records it for a sale from before this was asked.</summary>
public sealed class ChangeSalePayment(IAppDbContext db, IAuditLog audit)
{
    public async Task<Result<SaleDto>> ExecuteAsync(Guid saleId, SalePaymentRequest request, CurrentUser user)
    {
        var errors = new ValidationErrors();
        var (method, reference) = SalePayment.Read(request.PaymentMethod, request.PaymentReference, errors);
        if (errors.Any) return errors;

        var productIds = await db.SaleLines.Where(l => l.SaleId == saleId).Select(l => l.ProductId).Distinct().ToListAsync();
        if (productIds.Count == 0) return Result<SaleDto>.NotFound();

        await using var transaction = await db.BeginTransactionAsync();
        foreach (var productId in productIds.Order()) await db.LockProductAsync(productId);

        // Read the sale only after the locks, so a concurrent void has already committed and is seen as such.
        var sale = await db.Sales.Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == saleId);
        if (sale is null) return Result<SaleDto>.NotFound();
        if (sale.Status == SaleStatus.Voided) return Result<SaleDto>.Conflict("This sale is voided, so its payment cannot be changed.");

        var inquiryCustomer = await SaleQueries.InquiryCustomerAsync(db, sale);
        if (sale.PaymentMethod == method && sale.PaymentReference == reference) return SaleDto.From(sale, inquiryCustomer);

        var customer = inquiryCustomer ?? sale.CustomerName;
        var what = SaleSources.Describe(sale, customer);
        var summary = sale.PaymentMethod == method
            ? $"Changed the payment reference of {what}"
            : $"Changed the payment of {what} from {SalePayment.Label(sale.PaymentMethod)} to {SalePayment.Label(method)}";
        var changes = new ChangeSet()
            .Add("paymentMethod", SalePayment.Label(sale.PaymentMethod), SalePayment.Label(method))
            .Add("paymentReference", sale.PaymentReference, reference);
        sale.PaymentMethod = method;
        sale.PaymentReference = reference;
        audit.Record(new AuditRecord(
            AuditAreas.Sales, "sale.payment_changed", summary, "Sale", sale.Id.ToString(), customer, changes.ToList()), user);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return SaleDto.From(sale, inquiryCustomer);
    }
}
