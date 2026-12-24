namespace MedicalDepot.Application.Reports;

public record SalesTotals(int SalesCount, decimal Revenue, decimal VatRemoved, decimal Discount, decimal Cost, decimal Profit);
public record DailySalesRow(DateOnly Date, int SalesCount, decimal Revenue, decimal VatRemoved, decimal Discount, decimal Cost, decimal Profit);
/// <param name="Days">Every day of the range, newest first.</param>
public record DailySalesDto(DateOnly From, DateOnly To, List<DailySalesRow> Days, SalesTotals Total);
public record DaySaleRow(Guid Id, DateTimeOffset SoldAt, string? CustomerName, string Source, string? DiscountType, bool Voided, decimal Total, string SoldBy);
public record DayItemRow(Guid ProductId, string Name, int Quantity, decimal Revenue, decimal Cost, decimal Profit);
public record DayDiscountRow(string Type, int SalesCount, decimal VatRemoved, decimal Discount);
public record SalesDayDto(DateOnly Date, SalesTotals Total, List<DaySaleRow> Sales, List<DayItemRow> Items, List<DayDiscountRow> Discounts);
