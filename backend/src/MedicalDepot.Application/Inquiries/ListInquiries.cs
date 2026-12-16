using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

public record InquiryQuery(InquiryStatus? Status, int Page, int PageSize, string? Search = null, bool FollowUpDue = false);

/// <summary>
/// One page of inquiries, newest first, optionally only those with a given status or whose name, phone or email contains the search text.
/// With <c>FollowUpDue</c> only the inquiries due for a call, oldest follow-up date first.
/// </summary>
public sealed class ListInquiries(IAppDbContext db, ITextSearch search, TimeProvider clock)
{
    public async Task<Result<PagedResult<InquiryDto>>> ExecuteAsync(InquiryQuery request)
    {
        var (page, pageSize) = Paging.Normalize(request.Page, request.PageSize);

        var query = db.Inquiries.AsNoTracking().AsQueryable();
        if (request.Status is { } s) query = query.Where(i => i.Status == s);
        if (request.FollowUpDue) query = query.DueOn(PhilippineTime.DateOf(clock.GetUtcNow()));

        if (!string.IsNullOrWhiteSpace(request.Search))
            query = search.WhereAnyContains(query, request.Search.Trim(), i => i.CustomerName, i => i.Phone, i => i.Email);

        var total = await query.CountAsync();
        var ordered = request.FollowUpDue
            ? query.OrderBy(i => i.FollowUpOn).ThenByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            : query.OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id);
        var rows = await ordered
            .Skip((page - 1) * pageSize).Take(pageSize)
            .WithItemsAndSale()
            .ToListAsync();
        var notes = await InquiryQueries.NotesFor(db, rows.Select(i => i.Id).ToList());
        return new PagedResult<InquiryDto>(rows.Select(i => InquiryDto.From(i, notes[i.Id])).ToList(), total, page, pageSize);
    }
}
