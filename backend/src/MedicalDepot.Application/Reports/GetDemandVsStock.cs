using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Reports;

public enum DemandStockStatus
{
    /// <summary>Stock is zero or below.</summary>
    Out,

    /// <summary>Stock is above zero but at or below the reorder level.</summary>
    Low,
}

public record DemandVsStockRow(
    Guid ProductId, string Sku, string Name, int StockOnHand, int ReorderLevel, DemandStockStatus Status, int Inquiries, int Units);

/// <summary>Products customers asked about in a period that the shop cannot (or soon cannot) supply.</summary>
public sealed class GetDemandVsStock(IAppDbContext db, TimeProvider clock, ISystemSettings settings)
{
    public const int Size = 50;

    public async Task<Result<List<DemandVsStockRow>>> ExecuteAsync(string? range)
    {
        var parsed = ReportRange.Parse(range, ReportOptions.From(settings).DefaultDays);
        if (parsed is null) return ReportRange.InvalidRange();

        var now = clock.GetUtcNow();
        var demand = InquiryLines.Demand(await InquiryLines.LoadAsync(db, parsed.Start(now), now))
            .ToDictionary(d => d.ProductId);
        if (demand.Count == 0) return new List<DemandVsStockRow>();

        // Stock is the sum of the product's movements, the same figure the dashboard uses.
        var ids = demand.Keys.ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new
            {
                p.Id, p.Sku, p.Name, p.ReorderLevel,
                Stock = db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            })
            .ToListAsync();

        return products
            .Where(p => p.Stock <= p.ReorderLevel)
            .Select(p => new DemandVsStockRow(
                p.Id, p.Sku, p.Name, p.Stock, p.ReorderLevel,
                p.Stock <= 0 ? DemandStockStatus.Out : DemandStockStatus.Low,
                demand[p.Id].Inquiries, demand[p.Id].Units))
            .OrderBy(r => r.Status)
            .ThenByDescending(r => r.Inquiries)
            .ThenByDescending(r => r.Units)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.ProductId)
            .Take(Size)
            .ToList();
    }
}
