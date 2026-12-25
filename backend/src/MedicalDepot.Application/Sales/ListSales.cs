using System.Linq.Expressions;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record SalesQuery(string? Period, string? Source, string? Search, int Page, int PageSize, string? Sort = null, string? Dir = null, string? Discount = null, string? Payment = null);

public record SaleSummaryDto(
    Guid Id, SaleSource Source, SaleStatus Status, string? CustomerName, Guid? InquiryId, decimal Total, int Units,
    DateTimeOffset SoldAt, string SoldBy, DiscountType? DiscountType, PaymentMethod? PaymentMethod);

/// <summary>
/// One page of sales, newest first unless asked otherwise, from an inquiry or not, voided ones included. The period is today unless asked otherwise,
/// and always today for a caller without the Sales module.
/// </summary>
public sealed class ListSales(IAppDbContext db, ITextSearch search, IPermissionStore permissions, TimeProvider clock)
{
    private static readonly string[] SortColumns = ["soldAt", "customer", "source", "status", "units", "total", "soldBy", "payment"];

    public async Task<Result<PagedResult<SaleSummaryDto>>> ExecuteAsync(SalesQuery request, CurrentUser user)
    {
        var errors = new ValidationErrors();
        SalesPeriod? period = SalesPeriod.Today;
        if (SaleQueries.SeesEveryDay(permissions, user) && !string.IsNullOrEmpty(request.Period))
        {
            period = SalesPeriodRules.Parse(request.Period);
            if (period is null) errors.Add("period", "Period must be today, 7d, month or all.");
        }
        SaleSource? source = null;
        if (!string.IsNullOrEmpty(request.Source))
        {
            source = SaleSources.Parse(request.Source);
            if (source is null) errors.Add("source", "Source must be WalkIn, Phone, Chat, Other or Inquiry.");
        }
        var discount = request.Discount?.ToLowerInvariant();
        if (!string.IsNullOrEmpty(discount) && discount != "any" && SaleDiscount.ParseType(discount) is null)
            errors.Add("discount", "Discount must be senior, pwd or any.");
        var unrecorded = string.Equals(request.Payment, "none", StringComparison.OrdinalIgnoreCase);
        var payment = SalePayment.Parse(request.Payment);
        if (!string.IsNullOrEmpty(request.Payment) && !unrecorded && payment is null)
            errors.Add("payment", "Payment must be Cash, GCash, Maya, Card, BankTransfer, Other or none.");
        var sort = Sorting.Parse(request.Sort, request.Dir, SortColumns, errors);
        if (errors.Any) return errors;

        var (page, pageSize) = Paging.Normalize(request.Page, request.PageSize);
        var query = db.Sales.AsNoTracking().AsQueryable();
        if (SalesPeriodRules.From(period!.Value, clock.GetUtcNow()) is { } start) query = query.Where(s => s.SoldAt >= start);
        if (source is { } wanted) query = query.Where(s => s.Source == wanted);
        if (discount == "any") query = query.Where(s => s.DiscountType != null);
        else if (SaleDiscount.ParseType(discount) is { } type) query = query.Where(s => s.DiscountType == type);
        if (unrecorded) query = query.Where(s => s.PaymentMethod == null);
        else if (payment is { } method) query = query.Where(s => s.PaymentMethod == method);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            var named = search.WhereAnyContains(db.Sales, term, s => s.CustomerName).Select(s => s.Id);
            var inquiries = search.WhereAnyContains(db.Inquiries, term, i => i.CustomerName).Select(i => i.Id);
            query = query.Where(s => s.InquiryId == null ? named.Contains(s.Id) : inquiries.Contains(s.InquiryId.Value));
        }

        var total = await query.CountAsync();
        var items = await Sorted(query, sort)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(s => new SaleSummaryDto(
                s.Id, s.Source, s.Status,
                s.InquiryId == null
                    ? s.CustomerName
                    : db.Inquiries.Where(i => i.Id == s.InquiryId).Select(i => i.CustomerName).FirstOrDefault(),
                s.InquiryId,
                s.Lines.Sum(l => l.Quantity * l.UnitPrice - l.VatRemoved - l.DiscountAmount), s.Lines.Sum(l => l.Quantity),
                s.SoldAt, s.SoldBy, s.DiscountType, s.PaymentMethod))
            .ToListAsync();
        return new PagedResult<SaleSummaryDto>(items, total, page, pageSize);
    }

    /// <summary>Equal rows are newest first; a sale with no customer name, or no recorded payment, comes last either way.</summary>
    private IQueryable<Sale> Sorted(IQueryable<Sale> query, SortOrder? sort)
    {
        var desc = sort?.Descending ?? true;
        if (sort is null or { Column: "soldAt" }) return query.OrderBy(s => s.SoldAt, desc).ThenBy(s => s.Id, desc);

        Expression<Func<Sale, string?>> customer = s => s.InquiryId == null
            ? s.CustomerName!.ToLower()
            : db.Inquiries.Where(i => i.Id == s.InquiryId).Select(i => i.CustomerName.ToLower()).FirstOrDefault();
        var sorted = sort.Column switch
        {
            "customer" => query.OrderBy(s => s.InquiryId == null && s.CustomerName == null).ThenBy(customer, desc),
            "source" => query.OrderBy(s => s.Source, desc),
            "status" => query.OrderBy(s => s.Status, desc),
            "payment" => query.OrderBy(s => s.PaymentMethod == null).ThenBy(s => s.PaymentMethod, desc),
            "units" => query.OrderBy(s => s.Lines.Sum(l => l.Quantity), desc),
            "total" => query.OrderBy(s => s.Lines.Sum(l => l.Quantity * l.UnitPrice - l.VatRemoved - l.DiscountAmount), desc),
            _ => query.OrderBy(s => s.SoldBy.ToLower(), desc),
        };
        return sorted.ThenByDescending(s => s.SoldAt).ThenByDescending(s => s.Id);
    }
}
