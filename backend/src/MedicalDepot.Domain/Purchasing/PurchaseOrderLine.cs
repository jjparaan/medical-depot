using MedicalDepot.Domain.Catalog;

namespace MedicalDepot.Domain.Purchasing;

/// <summary>One product on a purchase order: how many were ordered, at what unit cost, and how many have arrived.</summary>
public class PurchaseOrderLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PurchaseOrderId { get; set; }
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public int ReceivedQuantity { get; set; }
    public int Position { get; set; }
}
