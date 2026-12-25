using MedicalDepot.Application.Sales;

namespace MedicalDepot.Application.Reports;

public record SalesTotals(int SalesCount, decimal Revenue, decimal VatRemoved, decimal Discount, decimal Cost, decimal Profit);
/// <param name="Method">Null for sales without a recorded method.</param>
public record PaymentRow(string? Method, int SalesCount, decimal Total);
/// <summary>A day's cash count in short; the figures are those of the count itself.</summary>
public record DayCashDto(decimal Difference, decimal DifferenceNow, bool SalesChanged);
/// <param name="Cash">Null when the day was not counted.</param>
public record DailySalesRow(
    DateOnly Date, int SalesCount, decimal Revenue, decimal VatRemoved, decimal Discount, decimal Cost, decimal Profit, DayCashDto? Cash);
/// <param name="Days">Every day of the range, newest first.</param>
public record DailySalesDto(DateOnly From, DateOnly To, List<DailySalesRow> Days, SalesTotals Total, List<PaymentRow> Payments);
public record DaySaleRow(
    Guid Id, DateTimeOffset SoldAt, string? CustomerName, string Source, string? DiscountType, bool Voided, decimal Total, string SoldBy,
    string? PaymentMethod, string? PaymentReference);
public record DayItemRow(Guid ProductId, string Name, int Quantity, decimal Revenue, decimal Cost, decimal Profit);
public record DayDiscountRow(string Type, int SalesCount, decimal VatRemoved, decimal Discount);
public record SalesDayDto(
    DateOnly Date, SalesTotals Total, List<DaySaleRow> Sales, List<DayItemRow> Items, List<DayDiscountRow> Discounts,
    List<PaymentRow> Payments, CashCountDto? CashCount);
