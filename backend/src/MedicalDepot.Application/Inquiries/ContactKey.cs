namespace MedicalDepot.Application.Inquiries;

/// <summary>
/// How two inquiries are recognised as coming from the same customer. Customers have no accounts, so the only identity is
/// the contact details they typed: the same phone number (ignoring spaces, dashes and the country prefix) or the same email.
/// </summary>
public static class ContactKey
{
    /// <summary>The digits of a phone number with a Philippine +63/63 prefix folded to a leading 0; empty when there are no digits.</summary>
    public static string Phone(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsAsciiDigit).ToArray());
        return digits.Length >= 11 && digits.StartsWith("63", StringComparison.Ordinal) ? "0" + digits[2..] : digits;
    }

    /// <summary>The trimmed, lower-cased email; empty when there is none.</summary>
    public static string Email(string? email) => (email ?? "").Trim().ToLowerInvariant();
}
