using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Domain.Inquiries;

public enum InquiryStatus
{
    New = 1,
    Contacted = 2,
    Closed = 3,
}

public class Inquiry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public string? Message { get; set; }
    public InquiryStatus Status { get; set; } = InquiryStatus.New;
    public DateTimeOffset CreatedAt { get; set; }
    public List<InquiryItem> Items { get; set; } = [];
    public List<Sale> Sales { get; set; } = [];

    /// <summary>The calendar day (Philippine time) to call this customer back; null when none. Cleared when the inquiry closes.</summary>
    public DateOnly? FollowUpOn { get; set; }

    public List<InquiryNote> Notes { get; set; } = [];
}

/// <summary>An append-only remark on an inquiry. The author's name is copied at write time, like <c>Sale.SoldBy</c>.</summary>
public class InquiryNote
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InquiryId { get; set; }
    public string Text { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public string AuthorName { get; set; } = "";
}

/// <summary>A line on an inquiry. Name and prescription flag are snapshots so history survives product edits.</summary>
public class InquiryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InquiryId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public bool IsPrescriptionOnly { get; set; }
}
