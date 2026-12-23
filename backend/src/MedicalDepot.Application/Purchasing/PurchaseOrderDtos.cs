using System.Globalization;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

public record PurchaseOrderLineRequest(Guid ProductId, int Quantity, decimal UnitCost);

public record PurchaseOrderRequest(Guid SupplierId, DateOnly? ExpectedOn, string? Notes, List<PurchaseOrderLineRequest>? Lines);

public record PurchaseOrderSummaryDto(
    Guid Id, string Number, string SupplierName, PurchaseOrderStatus Status, bool ClosedShort, DateOnly? ExpectedOn,
    decimal Total, int OrderedUnits, int ReceivedUnits, DateTimeOffset CreatedAt);

public record PurchaseOrderLineDto(
    Guid Id, Guid ProductId, string ProductName, string Sku, bool TracksExpiry, int Quantity, decimal UnitCost, int ReceivedQuantity);

public record PurchaseReceiptDto(Guid Id, string ProductName, int Quantity, string? LotNumber, string CreatedBy, DateTimeOffset CreatedAt);

public record PurchaseOrderDto(
    Guid Id, string Number, Guid SupplierId, string SupplierName, PurchaseOrderStatus Status, bool ClosedShort, DateOnly? ExpectedOn,
    string? Notes, decimal Total, string CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset? OrderedAt,
    IReadOnlyList<PurchaseOrderLineDto> Lines, IReadOnlyList<PurchaseReceiptDto> Receipts)
{
    /// <summary>The order must carry its supplier, its lines and each line's product.</summary>
    public static PurchaseOrderDto From(PurchaseOrder o) => new(
        o.Id, PurchaseOrderNumber.Format(o.Sequence), o.SupplierId, o.Supplier!.Name, o.Status, o.ClosedShort, o.ExpectedOn, o.Notes,
        o.Lines.Sum(l => l.Quantity * l.UnitCost), o.CreatedBy, o.CreatedAt, o.OrderedAt,
        o.Lines.OrderBy(l => l.Position)
            .Select(l => new PurchaseOrderLineDto(
                l.Id, l.ProductId, l.Product!.Name, l.Product.Sku, l.Product.TracksExpiry, l.Quantity, l.UnitCost, l.ReceivedQuantity))
            .ToList(),
        []);
}

/// <summary>The order number as people read and type it: <c>PO-0007</c>.</summary>
internal static class PurchaseOrderNumber
{
    private const string Prefix = "PO-";

    public static string Format(int sequence) => Prefix + sequence.ToString("0000", CultureInfo.InvariantCulture);

    /// <summary>The sequence a search term names (<c>PO-0007</c>, <c>po-7</c> or <c>7</c>), or null when it is not a number.</summary>
    public static int? Parse(string term)
    {
        var digits = term.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? term[Prefix.Length..] : term;
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var sequence) ? sequence : null;
    }
}

internal static class PurchaseOrderQueries
{
    /// <summary>The orders with everything <see cref="PurchaseOrderDto.From"/> reads.</summary>
    public static IQueryable<PurchaseOrder> WithDetails(this IQueryable<PurchaseOrder> orders) =>
        orders.Include(o => o.Supplier).Include(o => o.Lines).ThenInclude(l => l.Product);

    /// <summary>
    /// Inside the caller's transaction: locks the order, then reads it, so what is read cannot change before the commit.
    /// </summary>
    public static async Task<PurchaseOrder?> LockAndLoadOrderAsync(this IAppDbContext db, Guid id)
    {
        await db.LockPurchaseOrderAsync(id);
        return await db.PurchaseOrders.WithDetails().FirstOrDefaultAsync(o => o.Id == id);
    }
}
