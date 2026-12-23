using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Sales;

/// <summary>The ledger notes a sale writes, so a movement can be traced back to its inquiry, or to the sale itself when there is none.</summary>
internal static class SaleNotes
{
    private static string Short(Guid id) => id.ToString("N")[..8];
    public static string Sold(Sale sale) => sale.InquiryId is { } inquiryId ? $"Sale of inquiry {Short(inquiryId)}" : $"Sale {Short(sale.Id)}";
    public static string Void(Sale sale) => sale.InquiryId is { } inquiryId ? $"Void of sale of inquiry {Short(inquiryId)}" : $"Void of sale {Short(sale.Id)}";
}
