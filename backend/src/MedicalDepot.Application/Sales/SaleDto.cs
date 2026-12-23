using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Sales;

public record SaleLineDto(Guid ProductId, string ProductName, int Quantity, decimal UnitPrice, decimal LineTotal);

/// <summary>
/// A sale as staff see it: no cost anywhere. The void fields are null for a completed sale. <c>InquiryId</c> is null for a
/// sale that did not come from an inquiry; <c>CustomerName</c> is the inquiry's customer for one that did.
/// </summary>
public record SaleDto(
    Guid Id, Guid? InquiryId, SaleSource Source, string? CustomerName, SaleStatus Status, decimal Total,
    DateTimeOffset SoldAt, string SoldBy, DateTimeOffset? VoidedAt, string? VoidedBy, string? VoidReason, List<SaleLineDto> Lines)
{
    /// <param name="inquiryCustomer">The inquiry's customer name, for a sale from an inquiry.</param>
    public static SaleDto From(Sale sale, string? inquiryCustomer) => new(
        sale.Id, sale.InquiryId, sale.Source, sale.InquiryId is null ? sale.CustomerName : inquiryCustomer,
        sale.Status, sale.Lines.Sum(l => l.Quantity * l.UnitPrice), sale.SoldAt, sale.SoldBy,
        sale.VoidedAt, sale.VoidedBy, sale.VoidReason,
        sale.Lines.Select(l => new SaleLineDto(l.ProductId, l.ProductName, l.Quantity, l.UnitPrice, l.Quantity * l.UnitPrice)).ToList());
}
