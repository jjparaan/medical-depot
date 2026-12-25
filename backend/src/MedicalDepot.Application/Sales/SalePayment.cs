using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Sales;

/// <summary>What recording a sale and correcting its payment check about how it was paid.</summary>
internal static class SalePayment
{
    public const int MaxReferenceLength = 60;
    public const string MissingMessage = "Choose how it was paid.";
    public const string UnknownMessage = "Paid by must be Cash, GCash, Maya, Card, BankTransfer or Other.";

    /// <summary>The method with this name (any case), or null. Numbers are not accepted.</summary>
    public static PaymentMethod? Parse(string? text) =>
        Enum.GetValues<PaymentMethod>()
            .Where(m => string.Equals(m.ToString(), text, StringComparison.OrdinalIgnoreCase))
            .Select(m => (PaymentMethod?)m).FirstOrDefault();

    /// <summary>The method and reference to store; what is wrong goes into <paramref name="errors"/>. Cash has no reference.</summary>
    public static (PaymentMethod? Method, string? Reference) Read(string? method, string? reference, ValidationErrors errors)
    {
        var parsed = Parse(method);
        if (string.IsNullOrWhiteSpace(method)) errors.Add("paymentMethod", MissingMessage);
        else if (parsed is null) errors.Add("paymentMethod", UnknownMessage);
        var kept = parsed == PaymentMethod.Cash || string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (kept?.Length > MaxReferenceLength)
            errors.Add("paymentReference", $"Reference number must be {MaxReferenceLength} characters or fewer.");
        return (parsed, kept);
    }

    public static string Label(PaymentMethod? method) => method switch
    {
        null => "Not recorded",
        PaymentMethod.BankTransfer => "Bank transfer",
        { } m => m.ToString(),
    };
}
