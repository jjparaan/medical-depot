using MedicalDepot.Domain.Catalog;

namespace MedicalDepot.Domain.Inventory;

public enum StockReason
{
    Received = 1,
    Sold = 2,
    Adjustment = 3,
    Damaged = 4,
    Expired = 5,
    Returned = 6,
}

/// <summary>One immutable line of the stock ledger. Stock on hand is the sum of <see cref="QuantityChange"/>.</summary>
public class StockMovement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public int QuantityChange { get; set; }
    public StockReason Reason { get; set; }
    public string? Note { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
