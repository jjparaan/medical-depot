namespace MedicalDepot.Domain.Sales;

public enum SaleStatus
{
    Completed = 1,
    Voided = 2,
}

/// <summary>
/// A sale recorded from an inquiry; payment happened outside the app. Lines freeze the price and cost at the moment of
/// sale. A voided sale stays on record but drops out of every total.
/// </summary>
public class Sale
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InquiryId { get; set; }
    public SaleStatus Status { get; set; } = SaleStatus.Completed;
    public DateTimeOffset SoldAt { get; set; }
    public string SoldBy { get; set; } = "";
    public DateTimeOffset? VoidedAt { get; set; }
    public string? VoidedBy { get; set; }
    public string? VoidReason { get; set; }
    public List<SaleLine> Lines { get; set; } = [];
}

/// <summary>One product on a sale. Name, unit price and unit cost are snapshots, so later product edits never rewrite history.</summary>
public class SaleLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SaleId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal UnitCost { get; set; }

    /// <summary>Which batches the line took its stock from (empty for a product that does not track expiry).</summary>
    public List<SaleLineAllocation> Allocations { get; set; } = [];
}

/// <summary>Units of one sale line taken from one batch, so a void can return them to the same batch.</summary>
public class SaleLineAllocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SaleLineId { get; set; }
    public Guid BatchId { get; set; }
    public int Quantity { get; set; }
}
