using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

public record PurchaseOrderQuery(PurchaseOrderStatus? Status, string? Search, int Page, int PageSize);

/// <summary>One page of purchase orders, newest first, optionally of one status or matching a supplier name or order number.</summary>
public sealed class ListPurchaseOrders(IAppDbContext db, ITextSearch search)
{
    public async Task<Result<PagedResult<PurchaseOrderSummaryDto>>> ExecuteAsync(PurchaseOrderQuery request)
    {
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
        var rows = await query
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Sequence)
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
}
