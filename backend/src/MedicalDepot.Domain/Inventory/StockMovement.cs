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

    /// <summary>The batch the movement belongs to; set for every movement of a product that tracks expiry (except the unbatched half of the opening move made when tracking is turned on), null otherwise.</summary>
    public Guid? BatchId { get; set; }
    public StockBatch? Batch { get; set; }
    /// <summary>The purchase order line this movement received stock for; null for every other movement.</summary>
    public Guid? PurchaseOrderLineId { get; set; }
    public int QuantityChange { get; set; }
    public StockReason Reason { get; set; }
    public string? Note { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
