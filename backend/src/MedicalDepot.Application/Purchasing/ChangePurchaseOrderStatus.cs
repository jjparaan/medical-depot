using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Purchasing;

namespace MedicalDepot.Application.Purchasing;

public enum PurchaseOrderAction
{
    Order,
    Cancel,
    Close,
}

/// <summary>Marks an order as ordered, cancels it, or closes a partly received one short.</summary>
public sealed class ChangePurchaseOrderStatus(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public async Task<Result<PurchaseOrderDto>> ExecuteAsync(Guid id, PurchaseOrderAction action)
    {
        // Locked first, then read: of two callers changing the same order, the second sees what the first did.
        await using var transaction = await db.BeginTransactionAsync();
        var order = await db.LockAndLoadOrderAsync(id);
        if (order is null) return Result<PurchaseOrderDto>.NotFound();

        var before = order.Status;
        var number = PurchaseOrderNumber.Format(order.Sequence);
        string verb, summary;
        switch (action)
        {
            case PurchaseOrderAction.Order:
                if (before != PurchaseOrderStatus.Draft) return Refuse("Only a draft can be marked as ordered.", before);
                if (!order.Supplier!.IsActive)
                    return Result<PurchaseOrderDto>.Conflict(
                        $"{order.Supplier.Name} is inactive. Reactivate the supplier or choose another before ordering.");
                order.Status = PurchaseOrderStatus.Ordered;
                order.OrderedAt = clock.GetUtcNow();
                (verb, summary) = ("purchase_order.ordered", $"Marked purchase order {number} as ordered");
                break;

            case PurchaseOrderAction.Cancel:
                if (before is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Ordered))
                    return Refuse("Only a draft or ordered order can be cancelled.", before);
                order.Status = PurchaseOrderStatus.Cancelled;
                (verb, summary) = ("purchase_order.cancelled", $"Cancelled purchase order {number}");
                break;

            case PurchaseOrderAction.Close:
                if (before != PurchaseOrderStatus.PartlyReceived)
                    return Refuse("Only a partly received order can be closed short.", before);
                order.Status = PurchaseOrderStatus.Received;
                order.ClosedShort = true;
                (verb, summary) = ("purchase_order.closed_short", $"Closed purchase order {number} short");
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }

        audit.Record(new AuditRecord(
            AuditAreas.Purchasing, verb, summary, "PurchaseOrder", order.Id.ToString(), number,
            new ChangeSet().Add("Status", before, order.Status).ToList()));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return PurchaseOrderDto.From(order);
    }

    private static Result<PurchaseOrderDto> Refuse(string rule, PurchaseOrderStatus current) =>
        Result<PurchaseOrderDto>.Conflict($"{rule} This order is {PurchaseOrderText.State(current)}.");
}

/// <summary>How a status reads in a sentence.</summary>
internal static class PurchaseOrderText
{
    public static string State(PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.Draft => "a draft",
        PurchaseOrderStatus.Ordered => "ordered",
        PurchaseOrderStatus.PartlyReceived => "partly received",
        PurchaseOrderStatus.Received => "received",
        PurchaseOrderStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}
