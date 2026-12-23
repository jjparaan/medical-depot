using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Purchasing;

namespace MedicalDepot.Application.Purchasing;

public record ReceiptLineRequest(Guid LineId, int Quantity, string? LotNumber = null, DateOnly? ExpiryDate = null);

public record ReceivePurchaseOrderRequest(List<ReceiptLineRequest>? Lines);

/// <summary>
/// Receives all or part of a placed order: an ordinary Received stock movement per line, and the product's cost price becomes
/// the order's unit cost (unless the goods were free). One transaction: every line is received, or none.
/// </summary>
public sealed class ReceivePurchaseOrder(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public async Task<Result<PurchaseOrderDto>> ExecuteAsync(Guid id, ReceivePurchaseOrderRequest request, CurrentUser user)
    {
        await using var transaction = await db.BeginTransactionAsync();
        var order = await db.LockAndLoadOrderAsync(id);
        if (order is null) return Result<PurchaseOrderDto>.NotFound();
        var before = order.Status;
        if (before is not (PurchaseOrderStatus.Ordered or PurchaseOrderStatus.PartlyReceived))
            return Result<PurchaseOrderDto>.Conflict(
                $"Only an ordered or partly received order can be received. This order is {PurchaseOrderText.State(before)}.");

        var errors = new ValidationErrors();
        var chosen = MatchLines(order, request.Lines ?? [], errors);

        // Lock order everywhere: the order first, then every product in ascending id order. The products were read with the
        // order, before their locks, so they are read again: cost price and expiry tracking may have changed in between.
        foreach (var product in chosen.Select(c => c.Line.Product!).OrderBy(p => p.Id))
        {
            await db.LockProductAsync(product.Id);
            await db.Entry(product).ReloadAsync();
        }

        var now = clock.GetUtcNow();
        var today = ExpiryRules.Today(clock);
        var number = PurchaseOrderNumber.Format(order.Sequence);
        var lineChanges = new List<(string Field, string Before, string After)>();
        // Every line is tried even after an error, so that all errors are reported together; nothing is saved if there is any.
        foreach (var (index, line, asked) in chosen)
        {
            var product = line.Product!;
            var movementRequest = new StockMovementRequest(
                asked.Quantity, StockReason.Received, number, LotNumber: asked.LotNumber, ExpiryDate: asked.ExpiryDate);
            var lineErrors = StockMovementWriter.Validate(movementRequest, product.TracksExpiry, today);
            var added = lineErrors.Any
                ? null
                : await StockMovementWriter.AddAsync(
                    db, audit, new StockProduct(product.Id, product.Name, product.TracksExpiry), movementRequest, user, now, lineErrors);
            if (added is null)
            {
                AddLineErrors(errors, index, asked, lineErrors);
                continue;
            }

            added.Movement.PurchaseOrderLineId = line.Id;
            var label = $"{product.Name} ({product.Sku})";
            var received = line.ReceivedQuantity + asked.Quantity;
            var lot = added.Batch is null ? "" : $" (lot {added.Batch.LotNumber})";
            lineChanges.Add(($"Received: {label}", $"{line.ReceivedQuantity} of {line.Quantity}", $"{received} of {line.Quantity}{lot}"));
            line.ReceivedQuantity = received;
            if (line.UnitCost > 0 && line.UnitCost != product.CostPrice)
            {
                lineChanges.Add(($"Cost price: {label}", AuditText.Money(product.CostPrice), AuditText.Money(line.UnitCost)));
                product.CostPrice = line.UnitCost;
                product.UpdatedAt = now;
            }
        }
        if (errors.Any) return errors; // disposing the transaction rolls back

        order.Status = order.Lines.All(l => l.ReceivedQuantity >= l.Quantity)
            ? PurchaseOrderStatus.Received
            : PurchaseOrderStatus.PartlyReceived;
        // One change per line: the audit log cuts each value, so a joined list would lose the last lines of a long order.
        var changes = new ChangeSet().Add("Status", before, order.Status);
        foreach (var (field, from, to) in lineChanges) changes.Add(field, from, to);
        var units = chosen.Sum(c => (long)c.Asked.Quantity);
        audit.Record(new AuditRecord(
            AuditAreas.Purchasing, "purchase_order.received", $"Received {units} {(units == 1 ? "unit" : "units")} of purchase order {number}",
            "PurchaseOrder", order.Id.ToString(), number, changes.ToList()), user);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return await db.ToDtoAsync(order);
    }

    /// <summary>The order lines the request names, with their place in the request. A line whose id or quantity is wrong adds an error.</summary>
    private static List<(int Index, PurchaseOrderLine Line, ReceiptLineRequest Asked)> MatchLines(
        PurchaseOrder order, List<ReceiptLineRequest> requested, ValidationErrors errors)
    {
        var chosen = new List<(int, PurchaseOrderLine, ReceiptLineRequest)>();
        if (requested.Count == 0) errors.Add("lines", "Enter a quantity for at least one line.");

        var seen = new HashSet<Guid>();
        for (var i = 0; i < requested.Count; i++)
        {
            var asked = requested[i];
            var line = asked is null ? null : order.Lines.FirstOrDefault(l => l.Id == asked.LineId);
            if (line is null) { errors.Add($"lines[{i}].lineId", "This line is not on the order."); continue; }
            if (!seen.Add(line.Id)) { errors.Add($"lines[{i}].lineId", "This line is listed twice."); continue; }

            var outstanding = line.Quantity - line.ReceivedQuantity;
            if (asked!.Quantity < 1) errors.Add($"lines[{i}].quantity", "Quantity must be 1 or more.");
            else if (asked.Quantity > outstanding) errors.Add($"lines[{i}].quantity", $"At most {outstanding} still to receive.");
            else chosen.Add((i, line, asked));
        }
        return chosen;
    }

    /// <summary>A movement's errors under the names a receipt line gives its fields.</summary>
    private static void AddLineErrors(ValidationErrors errors, int index, ReceiptLineRequest asked, ValidationErrors lineErrors)
    {
        foreach (var (field, messages) in lineErrors.ToDictionary())
        {
            var name = field switch
            {
                "quantityChange" => "quantity",
                // A receipt has no batch to choose: a product that tracks no expiry was given a lot, or only a date.
                "batchId" => string.IsNullOrWhiteSpace(asked.LotNumber) ? "expiryDate" : "lotNumber",
                _ => field,
            };
            foreach (var message in messages) errors.Add($"lines[{index}].{name}", message);
        }
    }
}
