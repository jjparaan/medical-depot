namespace MedicalDepot.Domain.Purchasing;

/// <summary>An order placed with a supplier. Its receiving history is the stock movements linked to its lines.</summary>
public class PurchaseOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Drawn from a database sequence when the order is first saved; gaps are allowed, numbers are never reused.</summary>
    public int Sequence { get; set; }
    public Guid SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;
    public DateOnly? ExpectedOn { get; set; }
    public string? Notes { get; set; }

    /// <summary>True when the order was closed with units still outstanding.</summary>
    public bool ClosedShort { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? OrderedAt { get; set; }
    public List<PurchaseOrderLine> Lines { get; set; } = [];
}
