namespace MedicalDepot.Domain.Sales;

public enum SaleStatus
{
    Completed = 1,
    Voided = 2,
}

/// <summary>Where a sale came from.</summary>
public enum SaleSource
{
    /// <summary>Recorded from an inquiry; set by the server, never chosen by staff.</summary>
    Inquiry = 1,
    WalkIn = 2,
    Phone = 3,
    Chat = 4,
    Other = 5,
}

/// <summary>
/// A sale, recorded from an inquiry or without one (counter, phone, chat); payment happened outside the app. Lines freeze the price and cost at the moment of
/// sale. A voided sale stays on record but drops out of every total.
/// </summary>
public class Sale
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The inquiry it came from; null exactly when <see cref="Source"/> is not <see cref="SaleSource.Inquiry"/>.</summary>
    public Guid? InquiryId { get; set; }

    public SaleSource Source { get; set; } = SaleSource.Inquiry;

    /// <summary>The optional name on a sale without an inquiry. A sale from an inquiry takes the name from the inquiry.</summary>
    public string? CustomerName { get; set; }

    /// <summary>The senior citizen / PWD claim: all three are null, or all three are set.</summary>
    public DiscountType? DiscountType { get; set; }
    public string? DiscountName { get; set; }
    public string? DiscountIdNumber { get; set; }

    /// <summary>The number of the BIR invoice the store issued for this sale, when staff noted it.</summary>
    public string? InvoiceNumber { get; set; }

    /// <summary>How it was paid; null on a sale recorded before this was asked.</summary>
    public PaymentMethod? PaymentMethod { get; set; }

    /// <summary>The reference number of a payment, when staff noted one; never set for cash.</summary>
    public string? PaymentReference { get; set; }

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

    /// <summary>The VAT taken out and the 20% taken off for a senior/PWD discount; 0 on a line that got none.</summary>
    public decimal VatRemoved { get; set; }
    public decimal DiscountAmount { get; set; }

    /// <summary>What the line was charged. Not stored; queries spell the same sum out.</summary>
    public decimal Net => Quantity * UnitPrice - VatRemoved - DiscountAmount;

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
