using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Sales;

/// <param name="LineTotal">What was charged: quantity x unit price, less <c>VatRemoved</c> and <c>DiscountAmount</c>.</param>
public record SaleLineDto(
    Guid ProductId, string ProductName, int Quantity, decimal UnitPrice, decimal LineTotal,
    decimal VatRemoved = 0, decimal DiscountAmount = 0);

/// <summary>
/// A sale as staff see it: no cost anywhere. The void fields are null for a completed sale. <c>InquiryId</c> is null for a
/// sale that did not come from an inquiry; <c>CustomerName</c> is the inquiry's customer for one that did. <c>PaymentMethod</c>
/// is null for a sale recorded before it was asked.
/// </summary>
public record SaleDto(
    Guid Id, Guid? InquiryId, SaleSource Source, string? CustomerName, SaleStatus Status, decimal Total,
    DateTimeOffset SoldAt, string SoldBy, DateTimeOffset? VoidedAt, string? VoidedBy, string? VoidReason, List<SaleLineDto> Lines,
    DiscountType? DiscountType, string? DiscountName, string? DiscountIdNumber, string? InvoiceNumber,
    decimal VatRemoved, decimal DiscountAmount, PaymentMethod? PaymentMethod, string? PaymentReference)
{
    /// <param name="inquiryCustomer">The inquiry's customer name, for a sale from an inquiry.</param>
    public static SaleDto From(Sale sale, string? inquiryCustomer) => new(
        sale.Id, sale.InquiryId, sale.Source, sale.InquiryId is null ? sale.CustomerName : inquiryCustomer,
        sale.Status, sale.Lines.Sum(l => l.Net), sale.SoldAt, sale.SoldBy,
        sale.VoidedAt, sale.VoidedBy, sale.VoidReason,
        sale.Lines.Select(l => new SaleLineDto(
            l.ProductId, l.ProductName, l.Quantity, l.UnitPrice, l.Net, l.VatRemoved, l.DiscountAmount)).ToList(),
        sale.DiscountType, sale.DiscountName, sale.DiscountIdNumber, sale.InvoiceNumber,
        sale.Lines.Sum(l => l.VatRemoved), sale.Lines.Sum(l => l.DiscountAmount),
        sale.PaymentMethod, sale.PaymentReference);
}
