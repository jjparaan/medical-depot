using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

/// <summary>One purchase order with its lines and receiving history.</summary>
public sealed class GetPurchaseOrder(IAppDbContext db)
{
    public async Task<Result<PurchaseOrderDto>> ExecuteAsync(Guid id)
    {
        var order = await db.PurchaseOrders.AsNoTracking().WithDetails().FirstOrDefaultAsync(o => o.Id == id);
        return order is null ? Result<PurchaseOrderDto>.NotFound() : await db.ToDtoAsync(order);
    }
}
