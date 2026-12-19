using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Dashboard;

public record LowStockItem(Guid ProductId, string Sku, string Name, int StockOnHand, int ReorderLevel);

public record ExpiryListItem(
    Guid ProductId, string ProductName, string Sku, Guid BatchId, string LotNumber, DateOnly ExpiryDate, int Quantity, int DaysLeft);

public record DashboardSummary(
    int TotalProducts,
    int PublishedProducts,
    long UnitsOnHand,
    decimal InventoryCostValue,
    decimal InventoryRetailValue,
    int LowStockCount,
    int OutOfStockCount,
    int OpenInquiries,
    int FollowUpsDue,
    IReadOnlyList<LowStockItem> LowStock,
    int ExpiredBatches,
    int ExpiredUnits,
    int ExpiringSoonBatches,
    int ExpiringSoonUnits,
    IReadOnlyList<ExpiryListItem> ExpiryList);

/// <summary>Stock and inquiry figures for the dashboard, plus the products furthest below their reorder level.</summary>
public sealed class GetDashboardSummary(IAppDbContext db, ISystemSettings settings, TimeProvider clock)
{
    // Aggregation happens in memory after one projected query. That is plenty for a shop-sized catalogue;
    // revisit with SQL aggregation or a materialised view if the catalogue grows into the tens of thousands.
    public async Task<Result<DashboardSummary>> ExecuteAsync()
    {
        var rows = await db.Products.AsNoTracking()
            .Select(p => new
            {
                p.Id, p.Sku, p.Name, p.Price, p.CostPrice, p.ReorderLevel, p.IsPublished,
                Stock = db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            })
            .ToListAsync();
        var openInquiries = await db.Inquiries.CountAsync(i => i.Status != InquiryStatus.Closed);
        var followUpsDue = await db.Inquiries.DueOn(ExpiryRules.Today(clock)).CountAsync();

        var today = ExpiryRules.Today(clock);
        var flagged = await ExpiryRules.FlaggedAsync(db, today, settings.GetInt(SettingNames.ExpiryAlertDays));
        var expired = flagged.Where(f => f.ExpiryDate < today).ToList();
        var soon = flagged.Where(f => f.ExpiryDate >= today).ToList();

        var low = rows.Where(r => r.Stock <= r.ReorderLevel).ToList();
        return new DashboardSummary(
            TotalProducts: rows.Count,
            PublishedProducts: rows.Count(r => r.IsPublished),
            UnitsOnHand: rows.Sum(r => (long)r.Stock),
            InventoryCostValue: rows.Sum(r => r.Stock * r.CostPrice),
            InventoryRetailValue: rows.Sum(r => r.Stock * r.Price),
            LowStockCount: low.Count,
            OutOfStockCount: rows.Count(r => r.Stock <= 0),
            OpenInquiries: openInquiries,
            FollowUpsDue: followUpsDue,
            LowStock: low
                .OrderBy(r => r.Stock - r.ReorderLevel).ThenBy(r => r.Name)
                .Take(settings.GetInt(SettingNames.DashboardLowStockListSize))
                .Select(r => new LowStockItem(r.Id, r.Sku, r.Name, r.Stock, r.ReorderLevel))
                .ToList(),
            ExpiredBatches: expired.Count,
            ExpiredUnits: expired.Sum(f => f.Quantity),
            ExpiringSoonBatches: soon.Count,
            ExpiringSoonUnits: soon.Sum(f => f.Quantity),
            ExpiryList: flagged
                .Take(settings.GetInt(SettingNames.DashboardExpiryListSize))
                .Select(f => new ExpiryListItem(f.ProductId, f.ProductName, f.Sku, f.BatchId, f.LotNumber, f.ExpiryDate, f.Quantity, f.ExpiryDate.DayNumber - today.DayNumber))
                .ToList());
    }
}
