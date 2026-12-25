using System.Linq.Expressions;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record CashCountsQuery(string? From, string? To, int Page, int PageSize, string? Sort = null, string? Dir = null);

/// <summary>One page of the counts of earlier days (never today's), newest first unless asked otherwise.</summary>
public sealed class ListCashCounts(IAppDbContext db, TimeProvider clock)
{
    private static readonly string[] SortColumns = ["date", "expected", "counted", "difference", "countedBy"];

    public async Task<Result<PagedResult<CashCountDto>>> ExecuteAsync(CashCountsQuery request)
    {
        var errors = new ValidationErrors();
        var from = ReadDay(request.From, "from", errors);
        var to = ReadDay(request.To, "to", errors);
        if (from > to) errors.Add("from", "From cannot be after To.");
        var sort = Sorting.Parse(request.Sort, request.Dir, SortColumns, errors);
        if (errors.Any) return errors;

        var (page, pageSize) = Paging.Normalize(request.Page, request.PageSize);
        var today = PhilippineTime.DateOf(clock.GetUtcNow());
        var query = db.CashCounts.AsNoTracking().Where(c => c.Date < today);
        if (from is { } first) query = query.Where(c => c.Date >= first);
        if (to is { } last) query = query.Where(c => c.Date <= last);

        var total = await query.CountAsync();
        var counts = await Sorted(query, sort).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var items = new List<CashCountDto>(counts.Count);
        // One day at a time: the days of a page can be far apart, with many sales between them.
        foreach (var count in counts)
            items.Add(CashCountDto.From(count, (await CashLedger.ByDayAsync(db, count.Date, count.Date)).GetValueOrDefault(count.Date)));
        return new PagedResult<CashCountDto>(items, total, page, pageSize);
    }

    private static DateOnly? ReadDay(string? text, string field, ValidationErrors errors)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var day = SalesDays.Parse(text);
        if (day is null) errors.Add(field, SalesDays.BadDateMessage);
        return day;
    }

    /// <summary>The computed amounts are spelled out so the database can sort by them. Equal rows are newest first.</summary>
    private static IQueryable<CashCount> Sorted(IQueryable<CashCount> query, SortOrder? sort)
    {
        var desc = sort?.Descending ?? true;
        if (sort is null or { Column: "date" }) return query.OrderBy(c => c.Date, desc);

        Expression<Func<CashCount, decimal>> expected = c => c.StartingCash + c.CashSales - c.Refunds - c.CashOut;
        Expression<Func<CashCount, decimal>> counted = c =>
            1000m * c.Bills1000 + 500m * c.Bills500 + 200m * c.Bills200 + 100m * c.Bills100 + 50m * c.Bills50 + 20m * c.Bills20 + c.Coins;
        Expression<Func<CashCount, decimal>> difference = c =>
            1000m * c.Bills1000 + 500m * c.Bills500 + 200m * c.Bills200 + 100m * c.Bills100 + 50m * c.Bills50 + 20m * c.Bills20 + c.Coins
            - (c.StartingCash + c.CashSales - c.Refunds - c.CashOut);
        var sorted = sort.Column switch
        {
            "expected" => query.OrderBy(expected, desc),
            "counted" => query.OrderBy(counted, desc),
            "difference" => query.OrderBy(difference, desc),
            _ => query.OrderBy(c => c.CountedBy.ToLower(), desc),
        };
        return sorted.ThenByDescending(c => c.Date);
    }
}
