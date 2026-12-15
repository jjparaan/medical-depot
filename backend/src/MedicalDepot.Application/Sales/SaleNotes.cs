namespace MedicalDepot.Application.Sales;

/// <summary>The ledger notes a sale writes, so a movement can be traced back to its inquiry.</summary>
internal static class SaleNotes
{
    private static string Short(Guid inquiryId) => inquiryId.ToString("N")[..8];
    public static string Sold(Guid inquiryId) => $"Sale of inquiry {Short(inquiryId)}";
    public static string Void(Guid inquiryId) => $"Void of sale of inquiry {Short(inquiryId)}";
}
