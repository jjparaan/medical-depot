using MedicalDepot.Application.Audit;
using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Sales;

/// <summary>How a sale's source is read from a request and worded in the audit log.</summary>
internal static class SaleSources
{
    /// <summary>The source with this name (any case), or null. Numbers are not accepted.</summary>
    public static SaleSource? Parse(string? text) =>
        Enum.GetValues<SaleSource>()
            .Where(s => string.Equals(s.ToString(), text, StringComparison.OrdinalIgnoreCase))
            .Select(s => (SaleSource?)s)
            .FirstOrDefault();

    /// <summary>How the audit log names a sale: by its customer, or without a name by its source and amount.</summary>
    public static string Describe(Sale sale, string? customer) => customer is not null
        ? $"the sale to {customer}"
        : $"{Phrase(sale.Source)} of {AuditText.Money(sale.Lines.Sum(l => l.Net))}";

    /// <summary>For example "a walk-in sale"; a source that says nothing useful is just "a sale".</summary>
    public static string Phrase(SaleSource source) => source switch
    {
        SaleSource.WalkIn => "a walk-in sale",
        SaleSource.Phone => "a phone sale",
        SaleSource.Chat => "a chat sale",
        _ => "a sale",
    };
}
