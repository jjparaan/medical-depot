using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Sales;

/// <param name="CashSales">As compared with when counted, like <paramref name="Refunds"/>, <paramref name="Expected"/> and <paramref name="Difference"/>.</param>
/// <param name="SalesChanged">The cash sales or refunds of the day differ now from those compared with.</param>
/// <param name="DifferenceNow">The counted amount against what the sales on record now expect.</param>
public record CashCountDto(
    DateOnly Date, int Attempt, int Bills1000, int Bills500, int Bills200, int Bills100, int Bills50, int Bills20, decimal Coins,
    decimal StartingCash, decimal CashOut, string? CashOutReason, decimal CashSales, decimal Refunds,
    decimal Expected, decimal Counted, decimal Difference, string CountedBy, DateTimeOffset CountedAt,
    bool SalesChanged, decimal DifferenceNow)
{
    internal static CashCountDto From(CashCount count, CashSums now) => new(
        count.Date, count.Attempt, count.Bills1000, count.Bills500, count.Bills200, count.Bills100, count.Bills50, count.Bills20, count.Coins,
        count.StartingCash, count.CashOut, count.CashOutReason, count.CashSales, count.Refunds,
        count.Expected, count.Counted, count.Difference, count.CountedBy, count.CountedAt,
        now.Sales != count.CashSales || now.Refunds != count.Refunds,
        count.Counted - (count.StartingCash + now.Sales - now.Refunds - count.CashOut));
}
