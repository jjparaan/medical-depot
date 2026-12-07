using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Data;
using MedicalDepot.Api.Inquiries;
using MedicalDepot.Api.Settings;
using Microsoft.EntityFrameworkCore;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Dashboard;

public record LowStockItem(Guid ProductId, string Sku, string Name, int StockOnHand, int ReorderLevel);

public record DashboardSummary(
    int TotalProducts,
    int PublishedProducts,
    long UnitsOnHand,
    decimal InventoryCostValue,
    decimal InventoryRetailValue,
    int LowStockCount,
    int OutOfStockCount,
    int OpenInquiries,
    IReadOnlyList<LowStockItem> LowStock);

public static class DashboardEndpoints
{
    public static IEndpointRouteBuilder MapDashboard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/dashboard/summary", Summary).RequirePermission(Permissions.Dashboard);
        return app;
    }

    // Aggregation happens in memory after one projected query. That is plenty for a shop-sized catalogue;
    // revisit with SQL aggregation or a materialised view if the catalogue grows into the tens of thousands.
    private static async Task<IResult> Summary(AppDbContext db, SystemSettingsCache settings)
    {
        var rows = await db.Products.AsNoTracking()
            .Select(p => new
            {
                p.Id, p.Sku, p.Name, p.Price, p.CostPrice, p.ReorderLevel, p.IsPublished,
                Stock = db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            })
            .ToListAsync();
        var openInquiries = await db.Inquiries.CountAsync(i => i.Status != InquiryStatus.Closed);

        var low = rows.Where(r => r.Stock <= r.ReorderLevel).ToList();
        return Results.Ok(new DashboardSummary(
            TotalProducts: rows.Count,
            PublishedProducts: rows.Count(r => r.IsPublished),
            UnitsOnHand: rows.Sum(r => (long)r.Stock),
            InventoryCostValue: rows.Sum(r => r.Stock * r.CostPrice),
            InventoryRetailValue: rows.Sum(r => r.Stock * r.Price),
            LowStockCount: low.Count,
            OutOfStockCount: rows.Count(r => r.Stock <= 0),
            OpenInquiries: openInquiries,
            LowStock: low
                .OrderBy(r => r.Stock - r.ReorderLevel).ThenBy(r => r.Name)
                .Take(settings.GetInt(SettingNames.DashboardLowStockListSize))
                .Select(r => new LowStockItem(r.Id, r.Sku, r.Name, r.Stock, r.ReorderLevel))
                .ToList()));
    }
}
