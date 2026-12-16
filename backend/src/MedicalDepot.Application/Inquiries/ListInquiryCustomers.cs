using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

public record InquiryCustomerQuery(InquiryStatus? Status, string? Search, int Page, int PageSize, bool FollowUpDue = false);

/// <summary>
/// One customer (inquiries that share a phone number or an email). The counts cover the whole history of the customer;
/// Inquiries holds only those matching the current status and search filter, newest first.
/// </summary>
public record InquiryCustomerDto(
    string Key, string CustomerName, List<string> Phones, List<string> Emails,
    int TotalInquiries, int NewCount, int ContactedCount, int ClosedCount,
    DateTimeOffset LatestAt, List<InquiryDto> Inquiries);

/// <summary>
/// The inbox grouped by customer, one page of customers at a time, most recently active first. Customers are the connected
/// components of "same phone or same email" over every inquiry; a customer is listed when at least one of their inquiries
/// matches the filter (with <c>FollowUpDue</c>, the due inquiries are the matching set). Grouping reads a light projection of all inquiries (no items) and loads the items only for the page.
/// </summary>
public sealed class ListInquiryCustomers(IAppDbContext db, ITextSearch search, TimeProvider clock)
{
    private sealed record Row(Guid Id, string CustomerName, string Phone, string? Email, InquiryStatus Status, DateTimeOffset CreatedAt);

    public async Task<Result<PagedResult<InquiryCustomerDto>>> ExecuteAsync(InquiryCustomerQuery request)
    {
        var (page, pageSize) = Paging.Normalize(request.Page, request.PageSize);

        var rows = await db.Inquiries.AsNoTracking()
            .Select(i => new Row(i.Id, i.CustomerName, i.Phone, i.Email, i.Status, i.CreatedAt))
            .ToListAsync();

        var matching = db.Inquiries.AsNoTracking().AsQueryable();
        if (request.Status is { } s) matching = matching.Where(i => i.Status == s);
        if (request.FollowUpDue) matching = matching.DueOn(PhilippineTime.DateOf(clock.GetUtcNow()));
        if (!string.IsNullOrWhiteSpace(request.Search))
            matching = search.WhereAnyContains(matching, request.Search.Trim(), i => i.CustomerName, i => i.Phone, i => i.Email);
        var matchingIds = (await matching.Select(i => i.Id).ToListAsync()).ToHashSet();

        var groups = Group(rows)
            .Where(g => g.Any(r => matchingIds.Contains(r.Id)))
            .Select(g => (Rows: g, Latest: g.Where(r => matchingIds.Contains(r.Id)).Max(r => r.CreatedAt)))
            .OrderByDescending(g => g.Latest)
            .ThenBy(g => g.Rows.Min(r => r.Id))
            .ToList();

        var pageGroups = groups.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var pageIds = pageGroups.SelectMany(g => g.Rows).Where(r => matchingIds.Contains(r.Id)).Select(r => r.Id).ToList();
        var loaded = (await db.Inquiries.AsNoTracking().WithItemsAndSale()
                .Where(i => pageIds.Contains(i.Id)).ToListAsync())
            .ToDictionary(i => i.Id);
        var notes = await InquiryQueries.NotesFor(db, loaded.Keys.ToList());

        var items = pageGroups.Select(g =>
        {
            var ordered = g.Rows.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).ToList();
            return new InquiryCustomerDto(
                Key: ordered.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).First().Id.ToString(),
                CustomerName: ordered[0].CustomerName,
                // One entry per distinct number, written the way the newest inquiry typed it.
                Phones: ordered.GroupBy(r => ContactKey.Phone(r.Phone) is { Length: > 0 } key ? key : r.Phone)
                    .Select(p => p.First().Phone).ToList(),
                Emails: ordered.Where(r => !string.IsNullOrWhiteSpace(r.Email)).Select(r => r.Email!)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                TotalInquiries: ordered.Count,
                NewCount: ordered.Count(r => r.Status == InquiryStatus.New),
                ContactedCount: ordered.Count(r => r.Status == InquiryStatus.Contacted),
                ClosedCount: ordered.Count(r => r.Status == InquiryStatus.Closed),
                LatestAt: g.Latest,
                Inquiries: ordered.Where(r => loaded.ContainsKey(r.Id)).Select(r => InquiryDto.From(loaded[r.Id], notes[r.Id])).ToList());
        }).ToList();

        return new PagedResult<InquiryCustomerDto>(items, groups.Count, page, pageSize);
    }

    /// <summary>Union-find over the contact keys: rows sharing any key end up in one group.</summary>
    private static List<List<Row>> Group(List<Row> rows)
    {
        var parent = Enumerable.Range(0, rows.Count).ToArray();
        int Find(int x)
        {
            while (parent[x] != x) x = parent[x] = parent[parent[x]];
            return x;
        }

        var firstRowWithKey = new Dictionary<string, int>();
        for (var i = 0; i < rows.Count; i++)
        {
            var keys = new List<string>(2);
            var phone = ContactKey.Phone(rows[i].Phone);
            if (phone.Length > 0) keys.Add("p:" + phone);
            var email = ContactKey.Email(rows[i].Email);
            if (email.Length > 0) keys.Add("e:" + email);
            if (keys.Count == 0) keys.Add("i:" + rows[i].Id);

            foreach (var key in keys)
            {
                if (firstRowWithKey.TryGetValue(key, out var other)) parent[Find(i)] = Find(other);
                else firstRowWithKey[key] = i;
            }
        }

        return rows.Select((row, i) => (Root: Find(i), Row: row))
            .GroupBy(x => x.Root)
            .Select(g => g.Select(x => x.Row).ToList())
            .ToList();
    }
}
