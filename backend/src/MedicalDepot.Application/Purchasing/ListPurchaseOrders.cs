using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

public record PurchaseOrderQuery(PurchaseOrderStatus? Status, string? Search, int Page, int PageSize, string? Sort = null, string? Dir = null);

/// <summary>One page of purchase orders, newest first unless asked otherwise, optionally of one status or matching a supplier name or order number.</summary>
public sealed class ListPurchaseOrders(IAppDbContext db, ITextSearch search)
{
    private static readonly string[] SortColumns = ["created", "number", "supplier", "status", "expected", "total"];

    public async Task<Result<PagedResult<PurchaseOrderSummaryDto>>> ExecuteAsync(PurchaseOrderQuery request)
    {
        var errors = new ValidationErrors();
        var sort = Sorting.Parse(request.Sort, request.Dir, SortColumns, errors);
        if (errors.Any) return errors;

        var (page, pageSize) = Paging.Normalize(request.Page, request.PageSize);

        var query = db.PurchaseOrders.AsNoTracking().AsQueryable();
        if (request.Status is { } status) query = query.Where(o => o.Status == status);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            var suppliers = search.WhereAnyContains(db.Suppliers, term, s => s.Name).Select(s => s.Id);
            var sequence = PurchaseOrderNumber.Parse(term);
            query = query.Where(o => suppliers.Contains(o.SupplierId) || (sequence != null && o.Sequence == sequence));
        }

        var total = await query.CountAsync();
        var rows = await Sorted(query, sort)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(o => new
            {
                o.Id,
                o.Sequence,
                SupplierName = o.Supplier!.Name,
                o.Status,
                o.ClosedShort,
                o.ExpectedOn,
                Total = o.Lines.Sum(l => l.Quantity * l.UnitCost),
                OrderedUnits = o.Lines.Sum(l => l.Quantity),
                ReceivedUnits = o.Lines.Sum(l => l.ReceivedQuantity),
                o.CreatedAt,
            })
            .ToListAsync();

        var items = rows
            .Select(o => new PurchaseOrderSummaryDto(
                o.Id, PurchaseOrderNumber.Format(o.Sequence), o.SupplierName, o.Status, o.ClosedShort, o.ExpectedOn,
                o.Total, o.OrderedUnits, o.ReceivedUnits, o.CreatedAt))
            .ToList();
        return new PagedResult<PurchaseOrderSummaryDto>(items, total, page, pageSize);
    }

    /// <summary>Statuses sort in the order an order goes through them; an order without an expected date comes last either way.</summary>
    private static IQueryable<PurchaseOrder> Sorted(IQueryable<PurchaseOrder> query, SortOrder? sort)
    {
        var desc = sort?.Descending ?? true;
        var sorted = sort?.Column switch
        {
            "number" => query.OrderBy(o => o.Sequence, desc),
            "supplier" => query.OrderBy(o => o.Supplier!.NameKey, desc),
            "status" => query.OrderBy(o =>
                o.Status == PurchaseOrderStatus.Draft ? 1
                : o.Status == PurchaseOrderStatus.Ordered ? 2
                : o.Status == PurchaseOrderStatus.PartlyReceived ? 3
                : o.Status == PurchaseOrderStatus.Received ? 4 : 5, desc),
            "expected" => query.OrderBy(o => o.ExpectedOn == null).ThenBy(o => o.ExpectedOn, desc),
            "total" => query.OrderBy(o => o.Lines.Sum(l => l.Quantity * l.UnitCost), desc),
            _ => query.OrderBy(o => o.CreatedAt, desc),
        };
        // Sequence is unique, so pages never repeat or skip an order.
        return sort?.Column == "created" ? sorted.ThenBy(o => o.Sequence, desc) : sorted.ThenByDescending(o => o.Sequence);
    }
}
