using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Sales;

public record SaleLineDto(Guid ProductId, string ProductName, int Quantity, decimal UnitPrice, decimal LineTotal);

/// <summary>A sale as staff see it: no cost anywhere. The void fields are null for a completed sale.</summary>
public record SaleDto(
    Guid Id, Guid InquiryId, SaleStatus Status, decimal Total, DateTimeOffset SoldAt, string SoldBy,
    DateTimeOffset? VoidedAt, string? VoidedBy, string? VoidReason, List<SaleLineDto> Lines)
{
    public static SaleDto From(Sale sale) => new(
        sale.Id, sale.InquiryId, sale.Status, sale.Lines.Sum(l => l.Quantity * l.UnitPrice), sale.SoldAt, sale.SoldBy,
        sale.VoidedAt, sale.VoidedBy, sale.VoidReason,
        sale.Lines.Select(l => new SaleLineDto(l.ProductId, l.ProductName, l.Quantity, l.UnitPrice, l.Quantity * l.UnitPrice)).ToList());
}
