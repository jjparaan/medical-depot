using System.Globalization;

namespace MedicalDepot.Application.Audit;

/// <summary>How amounts and days read in an audit summary: the same on every machine, whatever its culture.</summary>
internal static class AuditText
{
    /// <summary>Pesos with thousands separators and two decimals, for example <c>₱1,234.50</c>.</summary>
    public static string Money(decimal amount) => "₱" + amount.ToString("N2", CultureInfo.InvariantCulture);

    /// <summary>A day as the app shows it, for example <c>Mon, Dec 21</c>.</summary>
    public static string Day(DateOnly day) => day.ToString("ddd, MMM d", CultureInfo.InvariantCulture);

    /// <summary>A day for a before/after pair, as the API carries it: <c>yyyy-MM-dd</c>.</summary>
    public static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
