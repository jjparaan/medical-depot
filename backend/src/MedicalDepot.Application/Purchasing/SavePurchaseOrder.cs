using System.Globalization;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Purchasing;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Purchasing;

/// <summary>
/// Creates a draft order, or edits one. A draft is replaced whole; once ordered only the expected date and notes change
/// (the rest of the request is ignored); a received or cancelled order is fixed. An edit that changes nothing records nothing.
/// </summary>
public sealed class SavePurchaseOrder(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IAuditLog audit)
{
    public const int MaxLines = 100;
    public const int MaxQuantity = 1_000_000;
    private const int MaxNotes = 1000;

    /// <summary>With no <paramref name="id"/> a new order is created.</summary>
    public async Task<Result<PurchaseOrderDto>> ExecuteAsync(Guid? id, PurchaseOrderRequest request, CurrentUser user) =>
        id is { } existing ? await UpdateAsync(existing, request) : await CreateAsync(request, user);

    private async Task<Result<PurchaseOrderDto>> CreateAsync(PurchaseOrderRequest request, CurrentUser user)
    {
        var errors = new ValidationErrors();
        var notes = CleanNotes(request.Notes, errors);
        var (supplier, lines) = await ValidateContentsAsync(request, errors);
        if (errors.Any) return errors;

        var order = new PurchaseOrder
        {
            // Drawn before the save so that the audit entry, saved with the order, can name it.
            Sequence = await db.NextPurchaseOrderSequenceAsync(),
            SupplierId = supplier!.Id,
            Supplier = supplier,
            ExpectedOn = request.ExpectedOn,
            Notes = notes,
            CreatedBy = user.Name ?? user.Username ?? "unknown",
            CreatedAt = clock.GetUtcNow(),
            Lines = lines,
        };
        db.PurchaseOrders.Add(order);
        var number = PurchaseOrderNumber.Format(order.Sequence);
        Record(order, "purchase_order.created", $"Created purchase order {number} for {supplier.Name}");
        await db.SaveChangesAsync();
        return PurchaseOrderDto.From(order, []);
    }

    private async Task<Result<PurchaseOrderDto>> UpdateAsync(Guid id, PurchaseOrderRequest request)
    {
        // Locked, so an edit cannot replace the lines of an order that is being placed at the same moment.
        await using var transaction = await db.BeginTransactionAsync();
        var order = await db.LockAndLoadOrderAsync(id);
        if (order is null) return Result<PurchaseOrderDto>.NotFound();
        if (order.Status is PurchaseOrderStatus.Received or PurchaseOrderStatus.Cancelled)
            return Result<PurchaseOrderDto>.Conflict(
                $"This order is {PurchaseOrderText.State(order.Status)} and can no longer be edited.");

        var isDraft = order.Status == PurchaseOrderStatus.Draft;
        var errors = new ValidationErrors();
        var notes = CleanNotes(request.Notes, errors);
        var (supplier, lines) = isDraft ? await ValidateContentsAsync(request, errors) : (null, []);
        if (errors.Any) return errors;

        var changes = new ChangeSet();
        if (isDraft)
        {
            changes.Add("Supplier", order.Supplier!.Name, supplier!.Name);
            order.SupplierId = supplier.Id;
            order.Supplier = supplier;
        }
        changes
            .Add("Expected date", Iso(order.ExpectedOn), Iso(request.ExpectedOn))
            .Add("Notes", order.Notes, notes);
        order.ExpectedOn = request.ExpectedOn;
        order.Notes = notes;

        if (isDraft)
        {
            var before = order.Lines.OrderBy(l => l.Position).ToList();
            // Compared in order: moving a line is a change to save, too.
            if (!before.Select(Contents).SequenceEqual(lines.Select(Contents)))
            {
                AddLineChanges(changes, before, lines);
                db.PurchaseOrderLines.RemoveRange(order.Lines.ToList());
                order.Lines.Clear();
                foreach (var line in lines)
                {
                    line.PurchaseOrderId = order.Id;
                    // Added through the set: a new line carries its own key, which the order's collection would take for an existing row.
                    db.PurchaseOrderLines.Add(line);
                }
            }
        }

        if (changes.Any)
            Record(order, "purchase_order.updated", $"Edited purchase order {PurchaseOrderNumber.Format(order.Sequence)}", changes.ToList());
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return await db.ToDtoAsync(order);
    }

    private static string? CleanNotes(string? notes, ValidationErrors errors)
    {
        var cleaned = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (cleaned?.Length > MaxNotes) errors.Add("notes", "Notes must be 1000 characters or fewer.");
        return cleaned;
    }

    /// <summary>The supplier and lines of a draft. The lines are only complete when no error was added.</summary>
    private async Task<(Supplier? Supplier, List<PurchaseOrderLine> Lines)> ValidateContentsAsync(
        PurchaseOrderRequest request, ValidationErrors errors)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == request.SupplierId);
        if (supplier is null) errors.Add("supplierId", "Choose a supplier.");
        else if (!supplier.IsActive) errors.Add("supplierId", "This supplier is inactive.");

        var requested = request.Lines ?? [];
        var lines = new List<PurchaseOrderLine>();
        if (requested.Count is 0 or > MaxLines)
        {
            errors.Add("lines", "Add 1 to 100 lines.");
            return (supplier, lines);
        }

        var ids = requested.Where(l => l is not null).Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        // The same ceiling and range as a product's cost price (ProductRules).
        var maxPrice = settings.GetDecimal(SettingNames.ProductMaxRetailPrice);
        var maxText = maxPrice.ToString("N0", CultureInfo.InvariantCulture);
        var seen = new HashSet<Guid>();
        for (var i = 0; i < requested.Count; i++)
        {
            var line = requested[i];
            Product? product = null;
            if (line is null || !products.TryGetValue(line.ProductId, out product))
                errors.Add($"lines[{i}].productId", "Product does not exist.");
            else if (!seen.Add(line.ProductId))
                errors.Add($"lines[{i}].productId", "This product is already on the order.");
            if (line is null) continue;

            if (line.Quantity is < 1 or > MaxQuantity)
                errors.Add($"lines[{i}].quantity", "Quantity must be a whole number from 1 to 1,000,000.");
            if (line.UnitCost < 0 || line.UnitCost > maxPrice)
                errors.Add($"lines[{i}].unitCost", $"Unit cost must be between 0 and {maxText}.");

            lines.Add(new PurchaseOrderLine
            {
                ProductId = line.ProductId,
                Product = product,
                Quantity = line.Quantity,
                // Rounded as the column would, so what is returned and audited is what is stored.
                UnitCost = Math.Round(line.UnitCost, 2, MidpointRounding.AwayFromZero),
                Position = i,
            });
        }
        return (supplier, lines);
    }

    private static string? Iso(DateOnly? day) => day is { } d ? AuditText.Iso(d) : null;

    private static (Guid, int, decimal) Contents(PurchaseOrderLine line) => (line.ProductId, line.Quantity, line.UnitCost);

    /// <summary>
    /// One change per line added, removed or altered (at most twice <see cref="MaxLines"/>), so that every value stays well
    /// under the length the audit log cuts at, however long the order is.
    /// </summary>
    private static void AddLineChanges(ChangeSet changes, List<PurchaseOrderLine> before, List<PurchaseOrderLine> after)
    {
        var old = before.ToDictionary(l => l.ProductId);
        var kept = after.Select(l => l.ProductId).ToHashSet();
        var any = false;
        foreach (var line in after)
        {
            old.TryGetValue(line.ProductId, out var was);
            if (was is not null && Contents(was) == Contents(line)) continue;
            changes.Add(LineField(line), was is null ? null : LineValue(was), LineValue(line));
            any = true;
        }
        foreach (var line in before.Where(l => !kept.Contains(l.ProductId)))
        {
            changes.Add(LineField(line), LineValue(line), null);
            any = true;
        }
        if (!any) changes.Add("Line order", null, "Changed");
    }

    private static string LineField(PurchaseOrderLine line) => $"Line: {line.Product!.Name} ({line.Product.Sku})";

    private static string LineValue(PurchaseOrderLine line) =>
        $"{line.Quantity.ToString(CultureInfo.InvariantCulture)} at {AuditText.Money(line.UnitCost)}";

    private void Record(PurchaseOrder order, string action, string summary, IReadOnlyList<AuditChange>? changes = null) =>
        audit.Record(new AuditRecord(
            AuditAreas.Purchasing, action, summary, "PurchaseOrder", order.Id.ToString(), PurchaseOrderNumber.Format(order.Sequence),
            changes));
}
