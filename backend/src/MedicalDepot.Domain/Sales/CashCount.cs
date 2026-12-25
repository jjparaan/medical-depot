namespace MedicalDepot.Domain.Sales;

/// <summary>One Philippine day's count of the cash drawer. The sums it was compared with are kept, so a later change to a sale shows.</summary>
public class CashCount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly Date { get; set; }
    /// <summary>1 for the first count of the day, one more for each recount. Also the concurrency token.</summary>
    public int Attempt { get; set; } = 1;
    public int Bills1000 { get; set; }
    public int Bills500 { get; set; }
    public int Bills200 { get; set; }
    public int Bills100 { get; set; }
    public int Bills50 { get; set; }
    public int Bills20 { get; set; }
    public decimal Coins { get; set; }
    public decimal StartingCash { get; set; }
    public decimal CashOut { get; set; }
    public string? CashOutReason { get; set; }
    public decimal CashSales { get; set; }
    public decimal Refunds { get; set; }
    public string CountedBy { get; set; } = "";
    public DateTimeOffset CountedAt { get; set; }

    public decimal Counted => 1000m * Bills1000 + 500m * Bills500 + 200m * Bills200 + 100m * Bills100 + 50m * Bills50 + 20m * Bills20 + Coins;
    public decimal Expected => StartingCash + CashSales - Refunds - CashOut;
    public decimal Difference => Counted - Expected;
}
