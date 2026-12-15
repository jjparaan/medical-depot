using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Inquiries;

public record InquiryLineDto(Guid ProductId, string ProductName, int Quantity, bool IsPrescriptionOnly);

public record InquiryDto(
    Guid Id, string CustomerName, string Phone, string? Email, string? Message,
    InquiryStatus Status, DateTimeOffset CreatedAt, List<InquiryLineDto> Items, SaleDto? Sale)
{
    public static InquiryDto From(Inquiry i) => new(
        i.Id, i.CustomerName, i.Phone, i.Email, i.Message, i.Status, i.CreatedAt,
        i.Items.Select(x => new InquiryLineDto(x.ProductId, x.ProductName, x.Quantity, x.IsPrescriptionOnly)).ToList(),
        i.Sales.FirstOrDefault(s => s.Status == SaleStatus.Completed) is { } sale ? SaleDto.From(sale) : null);
}
