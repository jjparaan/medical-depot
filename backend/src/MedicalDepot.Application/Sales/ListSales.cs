using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record SalesQuery(string? Period, string? Source, string? Search, int Page, int PageSize);

public record SaleSummaryDto(
    Guid Id, SaleSource Source, SaleStatus Status, string? CustomerName, Guid? InquiryId, decimal Total, int Units,
    DateTimeOffset SoldAt, string SoldBy);

/// <summary>
/// One page of sales, newest first, from an inquiry or not, voided ones included. The period is today unless asked otherwise,
/// and always today for a caller without the Sales module.
/// </summary>
public sealed class ListSales(IAppDbContext db, ITextSearch search, IPermissionStore permissions, TimeProvider clock)
{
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
        if (errors.Any) return errors;

        var (page, pageSize) = Paging.Normalize(request.Page, request.PageSize);
        var query = db.Sales.AsNoTracking().AsQueryable();
        if (SalesPeriodRules.From(period!.Value, clock.GetUtcNow()) is { } start) query = query.Where(s => s.SoldAt >= start);
        if (source is { } wanted) query = query.Where(s => s.Source == wanted);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            var named = search.WhereAnyContains(db.Sales, term, s => s.CustomerName).Select(s => s.Id);
            var inquiries = search.WhereAnyContains(db.Inquiries, term, i => i.CustomerName).Select(i => i.Id);
            query = query.Where(s => s.InquiryId == null ? named.Contains(s.Id) : inquiries.Contains(s.InquiryId.Value));
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(s => s.SoldAt).ThenByDescending(s => s.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(s => new SaleSummaryDto(
                s.Id, s.Source, s.Status,
                s.InquiryId == null
                    ? s.CustomerName
                    : db.Inquiries.Where(i => i.Id == s.InquiryId).Select(i => i.CustomerName).FirstOrDefault(),
                s.InquiryId,
                s.Lines.Sum(l => l.Quantity * l.UnitPrice), s.Lines.Sum(l => l.Quantity),
                s.SoldAt, s.SoldBy))
            .ToListAsync();
        return new PagedResult<SaleSummaryDto>(items, total, page, pageSize);
    }
}
