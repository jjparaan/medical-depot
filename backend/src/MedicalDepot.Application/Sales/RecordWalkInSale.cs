using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record WalkInSaleLineRequest(Guid ProductId, int Quantity, decimal? UnitPrice);

/// <param name="Id">Created by the client, so sending the same sale twice records it once.</param>
/// <param name="Source">WalkIn (also when left out), Phone, Chat or Other.</param>
public record WalkInSaleRequest(
    Guid Id, string? Source, string? CustomerName, List<WalkInSaleLineRequest?>? Lines,
    DiscountRequest? Discount = null, string? InvoiceNumber = null,
    string? PaymentMethod = null, string? PaymentReference = null);

/// <param name="Created">False when the sale was already recorded by an earlier send of the same id.</param>
public record RecordedSale(SaleDto Sale, bool Created);

/// <summary>
/// Records a sale that did not come from an inquiry (counter, phone, chat): the sale and its Sold movements in one
/// transaction. Not enough stock for any line fails the whole sale; an id that is already recorded changes nothing.
/// </summary>
public sealed class RecordWalkInSale(IAppDbContext db, TimeProvider clock, IAuditLog audit, IPermissionStore permissions, ISystemSettings settings)
{
    public const int MaxLines = 100;
    public const int MaxCustomerNameLength = 120; // as on an inquiry
    private const string AlreadyRecorded =
        "This sale was already recorded and nothing was changed. Ask someone who can see all sales to check it.";

    /// <summary>How long a sale can be sent again after it was recorded, even when midnight has passed in between.</summary>
    private static readonly TimeSpan ResendWindow = TimeSpan.FromHours(1);

    public async Task<Result<RecordedSale>> ExecuteAsync(WalkInSaleRequest request, CurrentUser user)
    {
        var errors = new ValidationErrors();
        if (request.Id == Guid.Empty) errors.Add("id", "The sale needs an id.");
        else if (await ReplayAsync(request.Id, user) is { } recorded) return recorded;

        var source = request.Source is null ? SaleSource.WalkIn : SaleSources.Parse(request.Source);
        if (source is null or SaleSource.Inquiry) errors.Add("source", "Source must be WalkIn, Phone, Chat or Other.");

        var customerName = string.IsNullOrWhiteSpace(request.CustomerName) ? null : request.CustomerName.Trim();
        if (customerName?.Length > MaxCustomerNameLength)
            errors.Add("customerName", $"Name must be {MaxCustomerNameLength} characters or fewer.");

        var items = await ValidateLinesAsync(request.Lines ?? [], errors);
        var (method, reference) = SalePayment.Read(request.PaymentMethod, request.PaymentReference, errors);
        var sale = new Sale
        {
            Id = request.Id,
            CustomerName = customerName,
            PaymentMethod = method,
            PaymentReference = reference,
            SoldBy = user.Name ?? user.Username ?? "unknown",
        };
        var vatRegistered = SaleDiscount.VatRegistered(settings);
        List<Guid> sold = errors.Any ? [] : items.Select(i => i.ProductId).ToList();
        await SaleDiscount.ApplyAsync(db, sale, request.Discount, request.InvoiceNumber, sold, vatRegistered, errors);
        if (errors.Any) return errors;

        await using var transaction = await db.BeginTransactionAsync();
        await SaleWriter.LockProductsAsync(db, items);

        // Checked again after the locks: the same sale sent twice at once locks the same products, so the first send has
        // committed by now, and its own units must not make the second look short of stock.
        if (await ReplayAsync(request.Id, user) is { } raced) return raced;

        sale.Source = source!.Value;
        sale.SoldAt = clock.GetUtcNow();
        if (await SaleWriter.AddAsync(db, sale, items, ExpiryRules.Today(clock), vatRegistered, errors) is { } shortage)
            return Result<RecordedSale>.Conflict(shortage);
        if (errors.Any) return errors;

        var total = AuditText.Money(sale.Lines.Sum(l => l.Net));
        audit.Record(new AuditRecord(
            AuditAreas.Sales, "sale.recorded",
            $"Recorded {SaleSources.Phrase(sale.Source)} of {total}{(customerName is null ? "" : $" to {customerName}")}{SaleDiscount.AuditPhrase(sale.DiscountType)}",
            "Sale", sale.Id.ToString(), customerName), user);

        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            // The same id was sent at the same time with other products, so the locks did not serialise the two.
            await transaction.RollbackAsync();
            db.ChangeTracker.Clear();
            if (await ReplayAsync(request.Id, user) is { } winner) return winner;
            throw;
        }
        await transaction.CommitAsync();

        return new RecordedSale(SaleDto.From(sale, null), Created: true);
    }

    /// <summary>
    /// The answer when a sale with this id is already recorded, or null when there is none. A caller without the Sales module
    /// gets back only what a resend can be: a sale without an inquiry, sold today or within the last hour. Anything else is a
    /// conflict that says nothing about the sale, so an id cannot be used to read sales the caller may not see.
    /// </summary>
    private async Task<Result<RecordedSale>?> ReplayAsync(Guid id, CurrentUser user)
    {
        if (await SaleQueries.FindAsync(db, id) is not { } sale) return null;

        var now = clock.GetUtcNow();
        var mayRead = SaleQueries.SeesEveryDay(permissions, user)
            || (sale.InquiryId is null && (sale.SoldAt >= SalesPeriodRules.From(SalesPeriod.Today, now) || sale.SoldAt >= now - ResendWindow));
        return mayRead ? new RecordedSale(sale, Created: false) : Result<RecordedSale>.Conflict(AlreadyRecorded);
    }

    /// <summary>The lines as sale items; what is wrong with them goes into <paramref name="errors"/>.</summary>
    private async Task<List<SaleItem>> ValidateLinesAsync(List<WalkInSaleLineRequest?> lines, ValidationErrors errors)
    {
        var items = new List<SaleItem>();
        if (lines.Count == 0) errors.Add("lines", "Add at least one product.");
        else if (lines.Count > MaxLines) errors.Add("lines", $"A sale can have at most {MaxLines} products.");
        else if (lines.Any(l => l is null)) errors.Add("lines", "Each line must be a product with a quantity and a unit price.");
        else
        {
            var ids = lines.Select(l => l!.ProductId).Distinct().ToList();
            var known = await db.Products.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToHashSetAsync();
            var seen = new HashSet<Guid>();
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i]!;
                if (!known.Contains(line.ProductId)) errors.Add($"lines[{i}].productId", "Product not found.");
                else if (!seen.Add(line.ProductId)) errors.Add($"lines[{i}].productId", "This product is listed twice.");
                if (line.Quantity is < 1 or > SaleWriter.MaxQuantity)
                    errors.Add($"lines[{i}].quantity", $"Quantity must be a whole number from 1 to {SaleWriter.MaxQuantity}.");
                if (line.UnitPrice is not { } price || !SaleWriter.IsValidUnitPrice(price))
                    errors.Add($"lines[{i}].unitPrice", SaleWriter.UnitPriceMessage);
                items.Add(new SaleItem(line.ProductId, null, line.Quantity, line.UnitPrice ?? 0));
            }
        }
        return items;
    }
}
