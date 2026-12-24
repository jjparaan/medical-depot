using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Sales;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

/// <summary>The senior citizen / PWD claim sent with a sale. <c>Type</c> is <c>Senior</c> or <c>Pwd</c>.</summary>
public record DiscountRequest(string? Type, string? Name, string? IdNumber);

/// <summary>What both ways of recording a sale check about the discount and the invoice number.</summary>
internal static class SaleDiscount
{
    public const int MaxNameLength = 120;
    public const int MaxIdNumberLength = 40;
    public const int MaxInvoiceNumberLength = 40;
    public const string VatUnansweredMessage = "Set whether the store is VAT-registered in System Config first.";
    public const string NothingEligibleMessage = "None of these products gets the discount.";

    /// <summary>The store's answer to "VAT-registered?", or null while nobody has given one.</summary>
    public static bool? VatRegistered(ISystemSettings settings) =>
        settings.GetInt(SettingNames.StoreVatRegistered) switch { 1 => true, 2 => false, _ => null };

    /// <summary>The type with this name (any case), or null. Numbers are not accepted.</summary>
    public static DiscountType? ParseType(string? text) =>
        Enum.GetValues<DiscountType>()
            .Where(t => string.Equals(t.ToString(), text, StringComparison.OrdinalIgnoreCase))
            .Select(t => (DiscountType?)t)
            .FirstOrDefault();

    /// <summary>
    /// Writes the claim and the invoice number onto the sale; what is wrong with them goes into <paramref name="errors"/>.
    /// <paramref name="productIds"/> are the products being sold (empty when the lines themselves are wrong).
    /// </summary>
    public static async Task ApplyAsync(
        IAppDbContext db, Sale sale, DiscountRequest? discount, string? invoiceNumber,
        IReadOnlyCollection<Guid> productIds, bool? vatRegistered, ValidationErrors errors)
    {
        sale.InvoiceNumber = string.IsNullOrWhiteSpace(invoiceNumber) ? null : invoiceNumber.Trim();
        if (sale.InvoiceNumber?.Length > MaxInvoiceNumberLength)
            errors.Add("invoiceNumber", $"BIR invoice no. must be {MaxInvoiceNumberLength} characters or fewer.");

        if (discount is null) return;

        sale.DiscountType = ParseType(discount.Type);
        if (sale.DiscountType is null) errors.Add("discount.type", "Discount must be Senior or Pwd.");
        else if (vatRegistered is null) errors.Add("discount.type", VatUnansweredMessage);
        else if (productIds.Count > 0 && !await db.Products.AnyAsync(p => productIds.Contains(p.Id) && p.SeniorPwdDiscount))
            errors.Add("discount.type", NothingEligibleMessage);

        sale.DiscountName = discount.Name?.Trim() ?? "";
        if (sale.DiscountName.Length == 0) errors.Add("discount.name", "Enter the name on the ID.");
        else if (sale.DiscountName.Length > MaxNameLength)
            errors.Add("discount.name", $"Name must be {MaxNameLength} characters or fewer.");

        sale.DiscountIdNumber = discount.IdNumber?.Trim() ?? "";
        if (sale.DiscountIdNumber.Length == 0) errors.Add("discount.idNumber", "Enter the ID number.");
        else if (sale.DiscountIdNumber.Length > MaxIdNumberLength)
            errors.Add("discount.idNumber", $"ID number must be {MaxIdNumberLength} characters or fewer.");
    }

    /// <summary>What a discounted sale adds to its audit summary. The ID number never goes into the audit log.</summary>
    public static string AuditPhrase(DiscountType? type) => type switch
    {
        DiscountType.Senior => " with senior citizen discount",
        DiscountType.Pwd => " with PWD discount",
        _ => "",
    };
}
