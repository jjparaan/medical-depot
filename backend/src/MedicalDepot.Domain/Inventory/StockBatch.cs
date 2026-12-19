namespace MedicalDepot.Domain.Inventory;

/// <summary>
/// A lot of one product with its expiry date. A batch's balance is the sum of the movements that point at it; the batches of a
/// tracked product add up to its stock on hand. A batch is never deleted: it is history once it has movements.
/// </summary>
public class StockBatch
{
    /// <summary>The lot given to stock that was already on hand when expiry tracking was turned on (it has no expiry date).</summary>
    public const string OpeningLot = "OPENING";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public string LotNumber { get; set; } = "";

    /// <summary>The lot number trimmed and upper-cased: the unique key per product, so "a1" and "A1 " are one lot.</summary>
    public string LotKey { get; set; } = "";

    /// <summary>A calendar date (Philippine time); null only for an opening batch nobody has dated yet.</summary>
    public DateOnly? ExpiryDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public static string KeyOf(string lotNumber) => lotNumber.Trim().ToUpperInvariant();
}
